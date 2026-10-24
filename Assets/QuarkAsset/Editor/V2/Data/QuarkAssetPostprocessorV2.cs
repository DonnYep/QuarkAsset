using System;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的资源变更回调：
    /// <para>1. 资源移动/删除时让条目路径缓存失效（GUID 不变，重新解析即可）。</para>
    /// <para>2. 分组资产被删除时，把设置里残留的引用清掉；撤销删除/重新导入时再自动接回。</para>
    /// </summary>
    class QuarkAssetPostprocessorV2 : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths)
        {
            var assetsChanged = (movedAssets != null && movedAssets.Length > 0) || (deletedAssets != null && deletedAssets.Length > 0);
            if (assetsChanged)
                QuarkAssetEntryV2.InvalidatePathCache();

            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings != null)
            {
                var dirty = false;
                if (deletedAssets != null && deletedAssets.Length > 0)
                    dirty |= settings.RemoveMissingGroups(true) > 0;
                if (importedAssets != null && importedAssets.Length > 0)
                    dirty |= AdoptRestoredGroups(settings, importedAssets);
                if (dirty)
                {
                    QuarkAssetSettingsProviderV2.SaveDeferred(settings);
                    RefreshWindows();
                }
            }

            if (assetsChanged)
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>
        /// 分组资产重新出现（撤销删除/手动重建）时接回设置
        /// </summary>
        static bool AdoptRestoredGroups(QuarkAssetSettingsV2 settings, string[] importedAssets)
        {
            var added = false;
            for (int i = 0; i < importedAssets.Length; i++)
            {
                var path = importedAssets[i];
                if (!path.StartsWith(QuarkAssetSettingsProviderV2.GROUP_FOLDER + "/", StringComparison.Ordinal))
                    continue;
                if (!path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    continue;
                var group = AssetDatabase.LoadAssetAtPath<QuarkAssetGroupV2>(path);
                if (group == null || settings.Groups.Contains(group))
                    continue;
                if (settings.ContainsGroupName(group.GroupName))
                    continue;
                settings.AddGroup(group);
                added = true;
            }
            return added;
        }

        static void RefreshWindows()
        {
            var windows = Resources.FindObjectsOfTypeAll<QuarkAssetWindowV2>();
            for (int i = 0; i < windows.Length; i++)
            {
                if (windows[i] != null)
                    windows[i].RefreshGroups();
            }
        }
    }
}