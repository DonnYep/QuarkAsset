using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 编辑器通用工具（列头、图标、路径）
    /// </summary>
    public static class QuarkAssetEditorUtilityV2
    {
        /// <summary>
        /// 分组列表的列头
        /// </summary>
        /// <returns>多列头状态</returns>
        public static MultiColumnHeaderState CreateGroupHeader()
        {
            var columns = new MultiColumnHeaderState.Column[]
            {
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Group"),
                    headerTextAlignment = TextAlignment.Left,
                    sortedAscending = true,
                    sortingArrowAlignment = TextAlignment.Center,
                    width = 120,
                    minWidth = 104,
                    autoResize = true,
                    allowToggleVisibility = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Assets", "条目数量"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 44,
                    minWidth = 40,
                    maxWidth = 80,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Size", "资源总大小"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 52,
                    minWidth = 56,
                    maxWidth = 120,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Mode", "打包方式"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 112,
                    minWidth = 78,
                    maxWidth = 160,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Source", "Local 随包 / Remote 远端"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 80,
                    minWidth = 48,
                    maxWidth = 90,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Static", "静态资源（不参与热更）"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 42,
                    minWidth = 40,
                    maxWidth = 80,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("In Build", "是否参与构建"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 52,
                    minWidth = 46,
                    maxWidth = 90,
                    autoResize = false,
                    canSort = false
                }
            };
            return new MultiColumnHeaderState(columns);
        }

        /// <summary>
        /// 条目列表的列头
        /// </summary>
        /// <returns>多列头状态</returns>
        static Texture2D groupColorDot;

        /// <summary>
        /// 分组标识色用的小圆点（16x16 白色圆，绘制时用 GUI.color 着色）
        /// </summary>
        public static Texture2D GetGroupColorDot()
        {
            if (groupColorDot != null)
                return groupColorDot;
            const int size = 16;
            groupColorDot = new Texture2D(size, size, TextureFormat.RGBA32, false);
            groupColorDot.hideFlags = HideFlags.HideAndDontSave;
            var pixels = new Color[size * size];
            const float center = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var dx = x - center;
                    var dy = y - center;
                    var distance = Mathf.Sqrt(dx * dx + dy * dy);
                    var alpha = Mathf.Clamp01(6.6f - distance);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            groupColorDot.SetPixels(pixels);
            groupColorDot.Apply();
            return groupColorDot;
        }

        /// <summary>
        /// 画一个分组颜色圆点（带一点深色描边，浅色/深色皮肤都看得清）
        /// </summary>
        /// <param name="rect">位置</param>
        /// <param name="color">颜色</param>
        public static void DrawGroupColorDot(Rect rect, Color color)
        {
            if (rect.width <= 0f || rect.height <= 0f)
                return;
            var dot = GetGroupColorDot();
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), dot, ScaleMode.ScaleToFit);
            GUI.color = color;
            GUI.DrawTexture(rect, dot, ScaleMode.ScaleToFit);
            GUI.color = old;
        }
        public static MultiColumnHeaderState CreateEntryHeader()
        {
            var columns = new MultiColumnHeaderState.Column[]
            {
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Group", "资源所属分组；多选分组时用于区分来源"),
                    headerTextAlignment = TextAlignment.Left,
                    width = 130,
                    minWidth = 70,
                    autoResize = false,
                    allowToggleVisibility = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Address", "资源寻址键；慢速双击可重命名"),
                    headerTextAlignment = TextAlignment.Left,
                    width = 210,
                    minWidth = 120,
                    autoResize = false,
                    allowToggleVisibility = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Type", "资源类型"),
                    headerTextAlignment = TextAlignment.Left,
                    width = 112,
                    minWidth = 80,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Size", "文件大小"),
                    headerTextAlignment = TextAlignment.Center,
                    width = 72,
                    minWidth = 56,
                    maxWidth = 110,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Labels", "标签；PackTogetherByLabel 时按标签分桶"),
                    headerTextAlignment = TextAlignment.Left,
                    width = 120,
                    minWidth = 70,
                    autoResize = false,
                    canSort = false
                },
                new MultiColumnHeaderState.Column
                {
                    headerContent = new GUIContent("Asset Path", "工程内的资源路径"),
                    headerTextAlignment = TextAlignment.Left,
                    width = 260,
                    minWidth = 120,
                    autoResize = true,
                    canSort = false
                }
            };
            return new MultiColumnHeaderState(columns);
        }

        /// <summary>
        /// 打开目录
        /// </summary>
        /// <param name="absolutePath">绝对路径</param>
        public static void OpenFolder(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath))
                return;
            if (!Directory.Exists(absolutePath))
            {
                QuarkUtility.LogWarning("目录不存在：" + absolutePath);
                return;
            }
            EditorUtility.RevealInFinder(absolutePath);
        }

        /// <summary>
        /// 路径是否位于工程内
        /// </summary>
        /// <param name="path">绝对路径</param>
        /// <returns>是否在工程内</returns>
        public static bool IsInsideProject(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            var root = QuarkAssetBuilderV2.GetProjectRoot().Replace("\\", "/");
            return path.Replace("\\", "/").StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 取条目的图标
        /// </summary>
        /// <param name="entry">条目</param>
        /// <returns>图标</returns>
        public static Texture2D GetEntryIcon(QuarkAssetEntryV2 entry)
        {
            if (entry == null || !entry.IsValid)
                return EditorGUIUtility.FindTexture("console.erroricon");
            if (entry.IsScene)
                return EditorGUIUtility.FindTexture("SceneAsset Icon");
            var icon = AssetDatabase.GetCachedIcon(entry.AssetPath) as Texture2D;
            return icon != null ? icon : EditorGUIUtility.FindTexture("DefaultAsset Icon");
        }

        /// <summary>
        /// 取分组图标
        /// </summary>
        /// <param name="group">分组</param>
        /// <returns>图标</returns>
        public static Texture2D GetGroupIcon(QuarkAssetGroupV2 group)
        {
            if (group == null)
                return EditorGUIUtility.FindTexture("console.erroricon");
            if (group.EntryCount == 0)
                return EditorGUIUtility.FindTexture("FolderEmpty Icon");
            return EditorGUIUtility.FindTexture("Folder Icon");
        }

        /// <summary>
        /// 打包模式的中文名
        /// </summary>
        /// <param name="mode">模式</param>
        /// <returns>显示名</returns>
        public static string GetBundleModeName(QuarkBundleModeV2 mode)
        {
            switch (mode)
            {
                case QuarkBundleModeV2.PackSeparately:
                    return "Pack Separately";
                case QuarkBundleModeV2.PackTogetherByLabel:
                    return "Pack By Label";
                default:
                    return "Pack Together";
            }
        }

        /// <summary>
        /// 打包模式的短名（用于左侧列表的窄列）
        /// </summary>
        /// <param name="mode">模式</param>
        /// <returns>短名</returns>
        public static string GetBundleModeShortName(QuarkBundleModeV2 mode)
        {
            switch (mode)
            {
                case QuarkBundleModeV2.PackSeparately:
                    return "Separate";
                case QuarkBundleModeV2.PackTogetherByLabel:
                    return "By Label";
                default:
                    return "Together";
            }
        }

        /// <summary>
        /// 包体命名方式的显示名
        /// </summary>
        /// <param name="naming">命名方式</param>
        /// <returns>显示名</returns>
        public static string GetBundleNamingName(QuarkBundleNamingV2 naming)
        {
            switch (naming)
            {
                case QuarkBundleNamingV2.OnlyHash:
                    return "Only Hash";
                case QuarkBundleNamingV2.GroupName:
                    return "Group Name";
                default:
                    return "Name + Hash";
            }
        }

        /// <summary>
        /// 生成“把某组设为不可写”的说明
        /// </summary>
        /// <param name="group">分组</param>
        /// <returns>说明</returns>
        public static string GetGroupTooltip(QuarkAssetGroupV2 group)
        {
            if (group == null)
                return string.Empty;
            return string.Format("{0}\n{1} 个资源 / {2}\n{3}\n{4}",
                group.GroupName,
                group.EntryCount,
                QuarkUtility.FormatBytes(group.TotalSize),
                GetBundleModeName(group.BundleMode),
                group.ContentSource == QuarkContentSourceV2.Remote ? "远端发布" : "随包发布");
        }
    }
}
