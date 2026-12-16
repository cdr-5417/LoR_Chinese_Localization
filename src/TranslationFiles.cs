using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace LorTextOverrideTest
{
    // Shared by validation and every runtime loader. No directory is handed to
    // BaseMod's unfiltered GetFiles() loader.
    internal static class TranslationFiles
    {
        private static readonly Dictionary<string, XmlSerializer> Serializers =
            new Dictionary<string, XmlSerializer>();

        internal static string[] Enumerate(string directory, string prefix)
        {
            if (!Directory.Exists(directory)) return new string[0];
            return Directory.GetFiles(directory, "*.txt", SearchOption.AllDirectories)
                .Where(path => IsActive(path.Substring(directory.Length).TrimStart(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), prefix))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal static bool IsActive(string relativePath, string prefix)
        {
            string name = Path.GetFileName(relativePath);
            return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) &&
                relativePath.IndexOf("backup", StringComparison.OrdinalIgnoreCase) < 0 &&
                relativePath.IndexOf(".bak", StringComparison.OrdinalIgnoreCase) < 0 &&
                !name.EndsWith("~", StringComparison.Ordinal);
        }

        internal static XmlDocument Read(string path, string expectedRoot)
        {
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
            };
            var document = new XmlDocument { XmlResolver = null };
            using (XmlReader reader = XmlReader.Create(path, settings))
                document.Load(reader);
            if (document.DocumentElement == null ||
                (expectedRoot != null && document.DocumentElement.Name != expectedRoot))
                throw new InvalidDataException("Expected XML root: " + expectedRoot);
            return document;
        }

        internal static T Deserialize<T>(string path, string rootName)
        {
            XmlDocument document = Read(path, rootName);
            string key = typeof(T).FullName + "|" + rootName;
            XmlSerializer serializer;
            if (!Serializers.TryGetValue(key, out serializer))
            {
                serializer = new XmlSerializer(typeof(T), new XmlRootAttribute(rootName));
                Serializers.Add(key, serializer);
            }
            using (var reader = new XmlNodeReader(document))
                return (T)serializer.Deserialize(reader);
        }

        // Canonical BattleCardAbilities files own their IDs. Legacy Dice/Self
        // exports only supply IDs missing from canonical files.
        internal static int AbilityPriority(string path)
        {
            string name = Path.GetFileName(path);
            int separator = name.IndexOf('_');
            string category = separator < 0 ? name : name.Substring(separator + 1);
            return category.StartsWith("BattleCardAbilities", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        internal static Dictionary<string, LOR_XML.BattleCardAbilityDesc> LoadAbilities(
            string directory, string prefix, Action<string> report)
        {
            var result = new Dictionary<string, LOR_XML.BattleCardAbilityDesc>(StringComparer.Ordinal);
            var priority = new Dictionary<string, int>(StringComparer.Ordinal);
            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string path in Enumerate(directory, prefix))
            {
                try
                {
                    var root = Deserialize<LOR_XML.BattleCardAbilityDescRoot>(path, "BattleCardAbilityDescRoot");
                    var rows = root.cardDescList.ToDictionary(row => row.id, StringComparer.Ordinal);
                    if (rows.Keys.Any(string.IsNullOrEmpty))
                        throw new InvalidDataException("Empty ability ID.");
                    foreach (var pair in rows)
                    {
                        int rank = AbilityPriority(path);
                        LOR_XML.BattleCardAbilityDesc previous;
                        if (result.TryGetValue(pair.Key, out previous))
                        {
                            bool equal = (previous.desc ?? new List<string>()).SequenceEqual(
                                pair.Value.desc ?? new List<string>());
                            if (!equal) report("Conflicting ability " + pair.Key + ": " +
                                Path.GetFileName(owners[pair.Key]) + " / " + Path.GetFileName(path) +
                                "; canonical files take priority, equal-priority conflicts keep the first sorted file.");
                            if (priority[pair.Key] >= rank) continue;
                        }
                        result[pair.Key] = pair.Value;
                        priority[pair.Key] = rank;
                        owners[pair.Key] = path;
                    }
                }
                catch (Exception ex) { report("Skipped " + path + ": " + ex.Message); }
            }
            return result;
        }
    }

    // Restores only values this overlay still owns, preserving later changes by
    // other mods. Descriptors are reference types, so ownership is unambiguous.
    internal sealed class DictionaryOverlay<TKey, TValue> where TValue : class
    {
        private sealed class Entry
        {
            internal bool Existed;
            internal TValue Original;
            internal TValue Applied;
        }
        private readonly Dictionary<TKey, Entry> _entries = new Dictionary<TKey, Entry>();

        internal void Discard() { _entries.Clear(); }

        internal void CollectOwnedKeys(ISet<TKey> keys)
        {
            foreach (var key in _entries.Keys) keys.Add(key);
        }

        internal void Restore(IDictionary<TKey, TValue> target)
        {
            foreach (var pair in _entries)
            {
                TValue current;
                if (!target.TryGetValue(pair.Key, out current) ||
                    !ReferenceEquals(current, pair.Value.Applied)) continue;
                if (pair.Value.Existed) target[pair.Key] = pair.Value.Original;
                else target.Remove(pair.Key);
            }
            _entries.Clear();
        }

        internal void Apply(IDictionary<TKey, TValue> target, IDictionary<TKey, TValue> values)
        {
            Restore(target);
            Merge(target, values);
        }

        // Several files may contribute to one layer. Keep the original value
        // from before the first file, including when a later file repeats an ID.
        internal void Merge(IDictionary<TKey, TValue> target, IDictionary<TKey, TValue> values)
        {
            foreach (var pair in values)
            {
                TValue original;
                bool existed = target.TryGetValue(pair.Key, out original);
                Entry entry;
                if (!_entries.TryGetValue(pair.Key, out entry) ||
                    !existed || !ReferenceEquals(original, entry.Applied))
                {
                    entry = new Entry { Existed = existed, Original = original };
                    _entries[pair.Key] = entry;
                }
                entry.Applied = pair.Value;
                target[pair.Key] = pair.Value;
            }
        }
    }
}
