using System;
using System.Collections.ObjectModel;
using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace FerryKit
{
    /// <summary>
    /// Imports text assets into data tables according to a <see cref="DataImporterSetting"/> asset.
    /// </summary>
    public class DataImporter : EditorWindow
    {
        private const string _windowTitle = "Data Importer";
        private const string _defaultSettingDirectory = "Assets/Datas/Editor/";
        private const string _defaultSettingFileName = "DataImporterSetting.asset";
        private const string _defaultSettingPath = _defaultSettingDirectory + _defaultSettingFileName;
        private const float _buttonHeight = 30;

        private DataImporterSetting _settingAsset;
        private SerializedObject _serializedSetting;
        private ReorderableList _infoList;
        private Vector2 _scrollPosition;

        [MenuItem("FerryKit/" + _windowTitle)]
        public static void ShowWindow() => GetWindow<DataImporter>(_windowTitle);

        private void OnEnable()
        {
            if (_settingAsset == null)
            {
                _settingAsset = FindSettingAsset();
            }
        }

        private void OnDisable() => ReleaseSerializedSetting();

        private void OnGUI()
        {
            GUILayout.Label("📦 " + _windowTitle, EditorStyles.boldLabel);
            if (!DrawSettingAssetField())
                return;

            SyncSerializedSetting();
            DrawInfoList();
            DrawImportButtons();
        }

        // Setting asset.

        /// <summary>
        /// Prefers the asset at the default path, then a single asset anywhere in the project.
        /// Multiple candidates require an explicit selection.
        /// </summary>
        private static DataImporterSetting FindSettingAsset()
        {
            var setting = AssetDatabase.LoadAssetAtPath<DataImporterSetting>(_defaultSettingPath);
            if (setting != null)
                return setting;

            var guids = AssetDatabase.FindAssets($"t:{nameof(DataImporterSetting)}");
            if (guids.Length == 1)
                return AssetDatabase.LoadAssetAtPath<DataImporterSetting>(AssetDatabase.GUIDToAssetPath(guids[0]));

            if (guids.Length > 1)
            {
                Debug.LogWarning("Multiple DataImporterSetting assets were found. Select the Setting Asset explicitly.");
            }
            return null;
        }

        /// <summary>
        /// Creates the setting asset at the default path without overwriting an existing file.
        /// </summary>
        private static DataImporterSetting CreateSettingAsset()
        {
            var existing = AssetDatabase.LoadAssetAtPath<DataImporterSetting>(_defaultSettingPath);
            if (existing != null)
                return existing;

            // Application.dataPath is "<project>/Assets", so its parent resolves the project-relative asset path.
            string filePath = Path.Combine(Path.GetDirectoryName(Application.dataPath), _defaultSettingPath);
            if (File.Exists(filePath))
            {
                Debug.LogWarning($"An existing file already occupies {_defaultSettingPath}.");
                return null;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            var setting = CreateInstance<DataImporterSetting>();
            AssetDatabase.CreateAsset(setting, _defaultSettingPath);
            AssetDatabase.SaveAssetIfDirty(setting);
            AssetDatabase.Refresh();
            Debug.Log($"📄 Setting Asset created: {_defaultSettingPath}");
            return setting;
        }

        /// <summary>
        /// Draws the setting asset field, offering to create one when none is selected.
        /// Returns whether a setting asset is available.
        /// </summary>
        private bool DrawSettingAssetField()
        {
            if (_settingAsset == null)
            {
                EditorGUILayout.HelpBox("There is no configuration file (.asset).\nYou can create a file by clicking the Create button and manage it with Git.", MessageType.Warning);
                if (GUILayout.Button("Create Setting Asset", GUILayout.Height(_buttonHeight)))
                {
                    _settingAsset = CreateSettingAsset();
                }
            }
            _settingAsset = (DataImporterSetting)EditorGUILayout.ObjectField("Setting Asset", _settingAsset, typeof(DataImporterSetting), false);
            return _settingAsset != null;
        }

        // Info list.

        private void SyncSerializedSetting()
        {
            if (_serializedSetting == null || _serializedSetting.targetObject != _settingAsset)
            {
                ReleaseSerializedSetting();
                _serializedSetting = new SerializedObject(_settingAsset);
                _infoList = CreateInfoList(_serializedSetting);
            }
            _serializedSetting.Update();
        }

        /// <summary>
        /// Disposes the native SerializedObject explicitly instead of leaving it to the finalizer.
        /// </summary>
        private void ReleaseSerializedSetting()
        {
            _serializedSetting?.Dispose();
            _serializedSetting = null;
            _infoList = null;
        }

        private static ReorderableList CreateInfoList(SerializedObject setting)
        {
            var infos = setting.FindProperty(nameof(DataImporterSetting.infoList));
            return new ReorderableList(setting, infos)
            {
                drawHeaderCallback = static rect => EditorGUI.LabelField(rect, "Import Info List"),
                drawElementCallback = (rect, index, _, _) => DrawInfoElement(rect, infos.GetArrayElementAtIndex(index)),
                multiSelect = true,
            };
        }

        /// <summary>
        /// Draws one entry as "source to dest" on a single line.
        /// </summary>
        private static void DrawInfoElement(Rect rect, SerializedProperty info)
        {
            const float labelWidth = 15;
            const float spacing = 2.5f;
            float y = rect.y + 2;
            float height = EditorGUIUtility.singleLineHeight;
            var sourceRect = new Rect(rect.x, y, rect.width * 0.4f, height);
            var labelRect = new Rect(sourceRect.xMax + spacing, y, labelWidth, height);
            var destRect = new Rect(labelRect.xMax + spacing, y, rect.width * 0.6f - labelWidth - spacing * 2, height);
            EditorGUI.PropertyField(sourceRect, info.FindPropertyRelative(nameof(DataImporterSetting.Info.source)), GUIContent.none);
            EditorGUI.LabelField(labelRect, "to");
            EditorGUI.PropertyField(destRect, info.FindPropertyRelative(nameof(DataImporterSetting.Info.dest)), GUIContent.none);
        }

        private void DrawInfoList()
        {
            EditorGUILayout.Space(5);
            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
            _infoList.DoLayoutList();
            _serializedSetting.ApplyModifiedProperties();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.Space(10);
        }

        private void DrawImportButtons()
        {
            EditorGUILayout.BeginHorizontal();
            var height = GUILayout.Height(_buttonHeight);
            var selected = _infoList.selectedIndices;
            using (new EditorGUI.DisabledScope(selected.Count == 0))
            {
                if (GUILayout.Button($"Import Selects ({selected.Count})", height))
                {
                    ImportEntries(selected);
                }
            }
            if (GUILayout.Button("Import All", height))
            {
                ImportEntries(null);
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(10);
        }

        // Import.

        /// <summary>
        /// Imports the entries at <paramref name="indices"/>, or every entry when it is null, until the user cancels.
        /// </summary>
        private void ImportEntries(ReadOnlyCollection<int> indices)
        {
            try
            {
                int total = indices?.Count ?? _settingAsset.infoList.Count;
                for (int step = 0; step < total; ++step)
                {
                    int index = indices != null ? indices[step] : step;
                    if (!ImportEntry(index, step, total))
                        break;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>
        /// Imports one entry and saves only its destination asset. Returns false when the user cancels.
        /// </summary>
        private bool ImportEntry(int index, int step, int total)
        {
            var info = _settingAsset.infoList[index];
            if (info.source == null || info.dest == null)
            {
                Debug.LogWarning($"❌ Failed: source or dest is none. index: {index}");
                return true;
            }
            if (EditorUtility.DisplayCancelableProgressBar("Importing Data", $"Processing {info.source.name} ({step + 1}/{total})...", (float)step / total))
            {
                Debug.Log("🚫 Import Cancelled by user.");
                return false;
            }
            try
            {
                if (info.dest.Load(info.source.text))
                {
                    EditorUtility.SetDirty(info.dest);
                    AssetDatabase.SaveAssetIfDirty(info.dest);
                    Debug.Log($"✅ Imported: {info.source.name} to {info.dest.name}. index: {index}");
                }
                else
                {
                    Debug.LogError($"❌ Failed: {info.source.name} to {info.dest.name}. index: {index}");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            return true;
        }
    }
}
