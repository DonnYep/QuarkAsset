using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 配置资产与分组资产的创建/查找/删除；
    /// <para>默认布局：</para>
    /// <code>
    /// Assets/QuarkAssetData/QuarkAssetSettings.asset
    /// Assets/QuarkAssetData/Groups/&lt;GroupName&gt;.asset
    /// </code>
    /// UPM 安装时包目录只读，因此数据固定写在 Assets 根目录下。
    /// </summary>
    public static class QuarkAssetSettingsProviderV2
    {
        /// <summary>
        /// 配置根目录（Assets 根目录，UPM 安装时也位于包外，可写、可提交）
        /// </summary>
        public const string DATA_FOLDER = QuarkEditorConstant.DATA_ROOT;

        /// <summary>
        /// 分组目录
        /// </summary>
        public const string GROUP_FOLDER = DATA_FOLDER + "/Groups";

        /// <summary>
        /// 配置文件路径
        /// </summary>
        public const string SETTINGS_PATH = DATA_FOLDER + "/QuarkAssetSettings.asset";

        /// <summary>
        /// v2 早期版本使用的配置目录（仅为自动迁移旧数据）
        /// </summary>
        public const string LEGACY_DATA_FOLDER = "Assets/QuarkAsset/QuarkAssetData";

        /// <summary>
        /// v2 早期版本的配置文件路径
        /// </summary>
        public const string LEGACY_SETTINGS_PATH = LEGACY_DATA_FOLDER + "/QuarkAssetSettings.asset";

        /// <summary>
        /// 取配置资产路径
        /// </summary>
        /// <returns>资产路径</returns>
        public static string GetSettingsPath()
        {
            return SETTINGS_PATH;
        }

        /// <summary>
        /// 取配置资产（不存在时自动创建），并确保目录结构存在
        /// </summary>
        /// <returns>配置资产</returns>
        public static QuarkAssetSettingsV2 GetOrCreateSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(SETTINGS_PATH);
            if (settings != null)
            {
                EnsureFolders();
                return settings;
            }
            //兼容 v2 早期版本写在 Assets/QuarkAsset/QuarkAssetData 下的数据：
            //优先整体搬到 Assets/QuarkAssetData；搬不了（例如包目录只读）就继续用旧位置，避免丢配置。
            var legacy = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(LEGACY_SETTINGS_PATH);
            if (legacy != null)
            {
                var error = AssetDatabase.MoveAsset(LEGACY_DATA_FOLDER, DATA_FOLDER);
                if (string.IsNullOrEmpty(error))
                {
                    QuarkUtility.LogInfo(string.Format("已把 QuarkAssetData 从 {0} 迁移到 {1}", LEGACY_DATA_FOLDER, DATA_FOLDER));
                    settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(SETTINGS_PATH);
                    if (settings != null)
                        return settings;
                }
                else
                {
                    QuarkUtility.LogWarning("迁移 QuarkAssetData 失败，继续使用旧位置：" + error);
                    return legacy;
                }
            }
            EnsureFolders();
            settings = ScriptableObject.CreateInstance<QuarkAssetSettingsV2>();
            settings.name = "QuarkAssetSettings";
            AssetDatabase.CreateAsset(settings, SETTINGS_PATH);
            AssetDatabase.SaveAssets();
            QuarkUtility.LogInfo("已创建 QuarkAsset v2 配置：" + SETTINGS_PATH);
            return settings;
        }

        /// <summary>
        /// 确保配置目录存在
        /// </summary>
        public static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(DATA_FOLDER))
                AssetDatabase.CreateFolder("Assets", "QuarkAssetData");
            if (!AssetDatabase.IsValidFolder(GROUP_FOLDER))
                AssetDatabase.CreateFolder(DATA_FOLDER, "Groups");
        }

        /// <summary>
        /// 创建一个分组资产并加入配置
        /// </summary>
        /// <param name="settings">配置</param>
        /// <param name="groupName">组名；为空时自动生成</param>
        /// <returns>分组</returns>
        public static QuarkAssetGroupV2 CreateGroup(QuarkAssetSettingsV2 settings, string groupName)
        {
            if (settings == null)
                return null;
            EnsureFolders();
            if (string.IsNullOrEmpty(groupName))
                groupName = settings.GenerateUniqueGroupName("New Group");
            else if (settings.ContainsGroupName(groupName))
                groupName = settings.GenerateUniqueGroupName(groupName);

            //资产文件名不能有非法字符
            var safeName = SanitizeFileName(groupName);
            var path = GROUP_FOLDER + "/" + safeName + ".asset";
            var index = 1;
            while (File.Exists(path) || AssetDatabase.LoadAssetAtPath<QuarkAssetGroupV2>(path) != null)
            {
                path = GROUP_FOLDER + "/" + safeName + "_" + index + ".asset";
                index++;
            }
            var group = ScriptableObject.CreateInstance<QuarkAssetGroupV2>();
            group.name = groupName;
            group.GroupName = groupName;
            group.GroupColor = QuarkGroupColorV2.NextUnused(settings);
            if (!settings.HasRemoteConfiguration)
                group.ContentSource = QuarkContentSourceV2.Local;
            AssetDatabase.CreateAsset(group, path);
            settings.AddGroup(group);
            settings.SaveSettings();
            AssetDatabase.SaveAssets();
            return group;
        }

        /// <summary>
        /// 删除分组（同时删除资产文件）
        /// </summary>
        /// <param name="settings">配置</param>
        /// <param name="group">分组</param>
        /// <returns>是否删除成功</returns>
        /// <summary>
        /// 给没有标识色的旧分组补一个稳定颜色（仅编辑器识别用）
        /// </summary>
        /// <param name="settings">配置</param>
        public static void EnsureGroupColors(QuarkAssetSettingsV2 settings)
        {
            if (settings == null)
                return;
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                var group = settings.Groups[i];
                if (group == null || group.HasGroupColor)
                    continue;
                var path = AssetDatabase.GetAssetPath(group);
                group.GroupColor = QuarkGroupColorV2.FromGuid(string.IsNullOrEmpty(path) ? group.name : AssetDatabase.AssetPathToGUID(path));
                EditorUtility.SetDirty(group);
            }
        }
        public static bool DeleteGroup(QuarkAssetSettingsV2 settings, QuarkAssetGroupV2 group)
        {
            if (settings == null || group == null)
                return false;
            settings.RemoveGroup(group);
            settings.SaveSettings();
            var path = AssetDatabase.GetAssetPath(group);
            if (!string.IsNullOrEmpty(path))
                AssetDatabase.DeleteAsset(path);
            AssetDatabase.SaveAssets();
            return true;
        }

        /// <summary>
        /// 组名变更时同步重命名资产文件；
        /// </summary>
        /// <param name="group">分组</param>
        /// <param name="newName">新组名</param>
        /// <returns>最终生效的资产路径</returns>
        public static string RenameGroupAsset(QuarkAssetGroupV2 group, string newName)
        {
            if (group == null || string.IsNullOrEmpty(newName))
                return string.Empty;
            var oldPath = AssetDatabase.GetAssetPath(group);
            group.GroupName = newName;
            group.name = newName;
            var desiredPath = GROUP_FOLDER + "/" + SanitizeFileName(newName) + ".asset";
            if (string.IsNullOrEmpty(oldPath) || oldPath == desiredPath)
            {
                EditorUtility.SetDirty(group);
                return oldPath;
            }
            if (AssetDatabase.LoadAssetAtPath<QuarkAssetGroupV2>(desiredPath) != null)
            {
                //目标已存在，保留旧文件名，避免覆盖别人的资产
                EditorUtility.SetDirty(group);
                return oldPath;
            }
            var error = AssetDatabase.MoveAsset(oldPath, desiredPath);
            if (!string.IsNullOrEmpty(error))
            {
                QuarkUtility.LogWarning("重命名分组资产失败：" + error);
                EditorUtility.SetDirty(group);
                return oldPath;
            }
            EditorUtility.SetDirty(group);
            AssetDatabase.SaveAssets();
            return desiredPath;
        }

        /// <summary>
        /// 计算分组资产路径
        /// </summary>
        /// <param name="groupName">组名</param>
        /// <returns>资产路径</returns>
        public static string GetGroupAssetPath(string groupName)
        {
            return GROUP_FOLDER + "/" + SanitizeFileName(groupName) + ".asset";
        }

        static bool saveQueued;

        /// <summary>
        /// 延迟保存配置资产；
        /// 让 Build 页签的每次修改都立即落到 .asset 文件（可被 git 跟踪），
        /// 同时避免在 OnGUI 里逐帧触发 AssetDatabase.SaveAssets。
        /// </summary>
        /// <param name="settings">配置</param>
        public static void SaveDeferred(QuarkAssetSettingsV2 settings)
        {
            if (settings == null)
                return;
            EditorUtility.SetDirty(settings);
            if (saveQueued)
                return;
            saveQueued = true;
            EditorApplication.delayCall += () =>
            {
                saveQueued = false;
                if (settings == null)
                    return;
                AssetDatabase.SaveAssets();
            };
        }

        /// <summary>
        /// 打开配置文件
        /// </summary>
        /// <param name="settings">配置</param>
        public static void PingSettings(QuarkAssetSettingsV2 settings)
        {
            if (settings == null)
                return;
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Group";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (chars[i] == invalid[j])
                    {
                        chars[i] = '_';
                        break;
                    }
                }
            }
            return new string(chars);
        }
    }
}
