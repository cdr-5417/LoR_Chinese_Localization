using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class TmpMaterialCacheDiagnostics
    {
        internal static void Start()
        {
            if (UnityEngine.Object.FindObjectOfType<TmpMaterialCacheDiagnosticsBehaviour>() != null)
                return;
            GameObject host = new GameObject("LoRTextOverride.TmpMaterialCacheDiagnostics");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<TmpMaterialCacheDiagnosticsBehaviour>();
        }
    }

    public sealed class TmpMaterialCacheDiagnosticsBehaviour : MonoBehaviour
    {
        private const float IntervalSeconds = 60f;
        private readonly string _sessionId = Guid.NewGuid().ToString("N");
        private Type _managerType;
        private FieldInfo _fallbackMaterials;
        private FieldInfo _fallbackLookup;
        private FieldInfo _fallbackCleanup;
        private FieldInfo _maskingMaterials;
        private FieldInfo _isDirty;
        private string _path;
        private float _startedAt;
        private float _nextSampleAt;

        private void Awake()
        {
            _startedAt = Time.realtimeSinceStartup;
            _nextSampleAt = _startedAt;
            _managerType = typeof(TMP_Text).Assembly.GetType("TMPro.TMP_MaterialManager", false);
            if (_managerType != null)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                _fallbackMaterials = _managerType.GetField("m_fallbackMaterials", flags);
                _fallbackLookup = _managerType.GetField("m_fallbackMaterialLookup", flags);
                _fallbackCleanup = _managerType.GetField("m_fallbackCleanupList", flags);
                _maskingMaterials = _managerType.GetField("m_materialList", flags);
                _isDirty = _managerType.GetField("isFallbackListDirty", flags);
            }

            string directory = Path.Combine(
                Application.persistentDataPath, "ModConfigs", "LoRTextOverride");
            Directory.CreateDirectory(directory);
            _path = Path.Combine(directory, "tmp_material_cache_v1.csv");
            if (!File.Exists(_path))
            {
                File.AppendAllText(
                    _path,
                    "session_id,timestamp,elapsed_seconds,scene,language," +
                    "fallback_materials,fallback_lookup,cleanup_pending,zero_ref_entries," +
                    "total_references,max_references,masking_materials,is_dirty" +
                    Environment.NewLine,
                    Encoding.UTF8);
            }
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextSampleAt) return;
            _nextSampleAt = now + IntervalSeconds;
            WriteSample(now);
        }

        private void WriteSample(float now)
        {
            try
            {
                object fallbackObject = GetValue(_fallbackMaterials);
                int zeroRef = 0;
                int totalReferences = 0;
                int maxReferences = 0;
                IEnumerable entries = fallbackObject as IEnumerable;
                if (entries != null)
                {
                    foreach (object entry in entries)
                    {
                        PropertyInfo valueProperty = entry.GetType().GetProperty("Value");
                        object value = valueProperty == null ? null : valueProperty.GetValue(entry, null);
                        if (value == null) continue;
                        FieldInfo countField = value.GetType().GetField(
                            "count", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        int count = countField == null ? 0 : (int)countField.GetValue(value);
                        if (count <= 0) zeroRef++;
                        totalReferences += count;
                        if (count > maxReferences) maxReferences = count;
                    }
                }

                string line = _sessionId + "," +
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "," +
                    (now - _startedAt).ToString("0.0", CultureInfo.InvariantCulture) + "," +
                    Csv(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name) + "," +
                    Csv(TextDataModel.CurrentLanguage) + "," +
                    CollectionCount(fallbackObject) + "," +
                    CollectionCount(GetValue(_fallbackLookup)) + "," +
                    CollectionCount(GetValue(_fallbackCleanup)) + "," +
                    zeroRef + "," + totalReferences + "," + maxReferences + "," +
                    CollectionCount(GetValue(_maskingMaterials)) + "," +
                    BoolValue(GetValue(_isDirty));
                File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogError("[LoRTMP] Material cache diagnostic failed: " + ex.Message);
            }
        }

        private static object GetValue(FieldInfo field)
        {
            return field == null ? null : field.GetValue(null);
        }

        private static int CollectionCount(object value)
        {
            ICollection collection = value as ICollection;
            return collection == null ? -1 : collection.Count;
        }

        private static int BoolValue(object value)
        {
            return value is bool && (bool)value ? 1 : 0;
        }

        private static string Csv(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }
    }
}
