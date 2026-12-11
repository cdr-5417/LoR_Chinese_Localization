using System;
using System.IO;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class TranslationInventoryValidator
    {
        internal static void Validate()
        {
            string root = Path.Combine(ModPaths.Root, "Translations");
            if (!Directory.Exists(root)) return;
            int files = 0, errors = 0, ignored = 0;
            foreach (string path in Directory.GetFiles(root, "*.txt", SearchOption.AllDirectories))
            {
                string relative = path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar);
                string locale = relative.IndexOf(Path.DirectorySeparatorChar + "trcn" +
                    Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) >= 0 ? "trcn" : "cn";
                string prefix = locale == "cn" ? "CN_" : "TRCN_";
                if (!TranslationFiles.IsActive(relative, prefix))
                {
                    ignored++;
                    Debug.LogWarning("[LoRValidate] Inactive translation file: " + relative);
                    continue;
                }
                files++;
                try { TranslationFiles.Read(path, null); }
                catch (Exception ex)
                {
                    errors++;
                    Debug.LogWarning("[LoRValidate] File will be skipped: " + relative + ": " + ex.Message);
                }
            }
            Debug.Log("[LoRValidate] Translation inventory: files=" + files +
                ", ignored=" + ignored + ", invalid=" + errors +
                ". Optional files may be omitted; canonical ability files own duplicate IDs.");
        }
    }
}
