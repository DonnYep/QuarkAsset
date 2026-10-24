using System;
using System.Collections.Generic;
using System.IO;
using Quark.Asset;
using Quark.V2;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的「Play Mode」页签；
    /// <para>选择编辑器内的调试方式并一键进入播放：</para>
    /// <list type="bullet">
    /// <item>Asset Database：不打包，按 v2 分组直接读资源（最快）。</item>
    /// <item>Local Bundles：读 StreamingAssets 下已构建好的 v2 产物。</item>
    /// <item>Remote Update：先跑清单校验/下载，再从持久化目录加载。</item>
    /// </list>
    /// </summary>
    public class QuarkAssetPlayModeTabV2
    {
        const float ROW_HEIGHT = 20f;
        const float SECTION_HEIGHT = 22f;

        QuarkAssetWindowV2 window;
        QuarkAssetSettingsV2 settings;
        Vector2 scroll;

        /// <summary>
        /// 初始化
        /// </summary>
        /// <param name="parentWindow">父窗口</param>
        public void OnEnable(QuarkAssetWindowV2 parentWindow)
        {
            window = parentWindow;
        }

        /// <summary>
        /// 绑定配置
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        public void SetSettings(QuarkAssetSettingsV2 assetsSettings)
        {
            settings = assetsSettings;
        }

        /// <summary>
        /// 绘制
        /// </summary>
        /// <param name="rect">可用区域</param>
        public void OnGUI(Rect rect)
        {
            if (rect.width < 80f || rect.height < 40f)
                return;
            if (settings == null)
            {
                EditorGUI.HelpBox(new Rect(rect.x + 8f, rect.y + 8f, Mathf.Max(120f, rect.width - 16f), 44f), "尚未指定 QuarkAssetSettings。", MessageType.Info);
                return;
            }

            var viewRect = new Rect(rect.x, rect.y, rect.width, rect.height);
            var contentRect = new Rect(0f, 0f, Mathf.Max(100f, viewRect.width - 18f), Mathf.Max(viewRect.height, 620f));
            scroll = GUI.BeginScrollView(viewRect, scroll, contentRect);

            float y = 2f;
            var fieldRect = new Rect(2f, 0f, contentRect.width - 6f, ROW_HEIGHT);

            DrawSection(ref y, "Play Mode");
            DrawModeOption(ref y, contentRect.width, QuarkV2PlayModeHost.PlayMode.AssetDatabase,
                "Asset Database（最快，不打包）",
                "直接按 v2 分组读取工程里的资源，改完资源重进播放即可；不验证包体/清单。");
            DrawModeOption(ref y, contentRect.width, QuarkV2PlayModeHost.PlayMode.LocalBundles,
                "Local Bundles（用已构建产物）",
                "读取 StreamingAssets 下的 v2 产物（catalog + 包体），需要在 Build 页签构建过一次。");
            DrawModeOption(ref y, contentRect.width, QuarkV2PlayModeHost.PlayMode.RemoteUpdate,
                "Remote Update（先更新再加载）",
                "先向远端拉清单、校验/下载到 persistentDataPath，再从持久化目录加载；用来调热更链路。");

            y += 4f;
            fieldRect.y = y;
            var autoBootstrap = EditorGUI.Toggle(fieldRect, new GUIContent("Auto Bootstrap", "进入 Play Mode 时自动挂载调试宿主；关闭后可手动把 Host 挂到场景里"), QuarkAssetPlayModeV2.AutoBootstrap);
            if (autoBootstrap != QuarkAssetPlayModeV2.AutoBootstrap)
                QuarkAssetPlayModeV2.AutoBootstrap = autoBootstrap;
            y += ROW_HEIGHT + 4f;

            DrawSection(ref y, "Remote");
            fieldRect.y = y;
            var remoteUrl = EditorGUI.TextField(fieldRect, new GUIContent("Remote URL Override", "仅 RemoteUpdate 模式使用；留空则用 Settings 的 Remote Load URL"), QuarkAssetPlayModeV2.RemoteUrlOverride);
            if (remoteUrl != QuarkAssetPlayModeV2.RemoteUrlOverride)
                QuarkAssetPlayModeV2.RemoteUrlOverride = remoteUrl;
            y += ROW_HEIGHT + 2f;

            var effectiveRemote = QuarkAssetPlayModeV2.GetRemoteUrl(settings);
            GUI.Label(new Rect(2f, y, contentRect.width - 6f, ROW_HEIGHT), "生效地址：" + (string.IsNullOrEmpty(effectiveRemote) ? "<未配置>" : effectiveRemote), EditorStyles.miniLabel);
            y += ROW_HEIGHT + 2f;

            var localRemote = QuarkAssetPlayModeV2.GetLocalRemoteUrl(settings);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(localRemote)))
            {
                if (GUI.Button(new Rect(2f, y, 200f, 22f), "Use Local Remote Output"))
                {
                    QuarkAssetPlayModeV2.RemoteUrlOverride = localRemote;
                    QuarkAssetPlayModeV2.Mode = QuarkV2PlayModeHost.PlayMode.RemoteUpdate;
                    window.Repaint();
                }
            }
            if (GUI.Button(new Rect(208f, y, 120f, 22f), "Clear Override"))
                QuarkAssetPlayModeV2.RemoteUrlOverride = string.Empty;
            GUI.Label(new Rect(334f, y, Mathf.Max(40f, contentRect.width - 340f), 22f),
                string.IsNullOrEmpty(localRemote) ? "（尚未构建远端产物，无法用 file:// 调试）" : "已找到远端产物，可走 file://",
                EditorStyles.miniLabel);
            y += 28f;

            DrawSection(ref y, "Asset Database Dataset");
            DrawReadOnly(ref y, fieldRect, "Dataset Asset", QuarkAssetPlayModeV2.DATASET_PATH);
            if (GUI.Button(new Rect(2f, y, 180f, 22f), "Regenerate Dataset"))
            {
                string error;
                var dataset = QuarkAssetPlayModeV2.EnsureDataset(settings, out error);
                if (dataset == null)
                    QuarkUtility.LogError("[QuarkV2] 生成 dataset 失败：" + error);
                else
                    window.ShowNotification(new GUIContent("已生成 " + QuarkAssetPlayModeV2.DATASET_PATH));
            }
            if (GUI.Button(new Rect(188f, y, 120f, 22f), "Ping Dataset"))
            {
                var dataset = AssetDatabase.LoadAssetAtPath<QuarkDataset>(QuarkAssetPlayModeV2.DATASET_PATH);
                if (dataset != null)
                {
                    Selection.activeObject = dataset;
                    EditorGUIUtility.PingObject(dataset);
                }
            }
            y += 28f;

            DrawSection(ref y, "Actions");
            if (EditorApplication.isPlaying)
            {
                if (GUI.Button(new Rect(2f, y, 180f, 26f), "Exit Play Mode"))
                    EditorApplication.isPlaying = false;
                GUI.Label(new Rect(188f, y, Mathf.Max(40f, contentRect.width - 194f), 26f), "正在播放，宿主已按当前模式启动", EditorStyles.miniLabel);
            }
            else
            {
                if (GUI.Button(new Rect(2f, y, 180f, 26f), "Enter Play Mode"))
                    QuarkAssetPlayModeV2.EnterPlayMode(settings);
                if (GUI.Button(new Rect(188f, y, 210f, 26f), "Create Host In Current Scene"))
                    QuarkAssetPlayModeV2.CreateHostInScene(settings);
            }
            y += 32f;

            DrawHints(ref y, contentRect.width);
            GUI.EndScrollView();
        }

        void DrawModeOption(ref float y, float width, QuarkV2PlayModeHost.PlayMode mode, string title, string description)
        {
            var selected = QuarkAssetPlayModeV2.Mode == mode;
            var toggleRect = new Rect(4f, y, width - 8f, ROW_HEIGHT);
            var newSelected = GUI.Toggle(toggleRect, selected, title, EditorStyles.radioButton);
            if (newSelected && !selected)
                QuarkAssetPlayModeV2.Mode = mode;
            y += ROW_HEIGHT;
            GUI.Label(new Rect(24f, y, width - 28f, ROW_HEIGHT), description, EditorStyles.miniLabel);
            y += ROW_HEIGHT + 2f;
        }

        void DrawHints(ref float y, float width)
        {
            var lines = new List<string>();
            var mode = QuarkAssetPlayModeV2.Mode;
            if (mode == QuarkV2PlayModeHost.PlayMode.AssetDatabase)
            {
                lines.Add("Asset Database 模式：不需要构建；会现场生成 " + QuarkAssetPlayModeV2.DATASET_PATH + "（可再生，已被 .gitignore 忽略）。");
                lines.Add("加载 API 仍是 v1 的 QuarkResources，业务代码无需改动。");
            }
            else if (mode == QuarkV2PlayModeHost.PlayMode.LocalBundles)
            {
                var path = Path.Combine(Application.streamingAssetsPath, settings.StreamingAssetsRelativePath);
                var manifest = Path.Combine(path, "QuarkManifest.json");
                lines.Add("Local Bundles 模式会读取：" + path);
                lines.Add(File.Exists(manifest) ? "已找到 QuarkManifest.json，可以直接进入播放。" : "尚未找到 QuarkManifest.json：请先在 Build 页签点 Build。");
                var localGroups = 0;
                for (int i = 0; i < settings.Groups.Count; i++)
                {
                    if (settings.Groups[i] != null && settings.Groups[i].IncludeInBuild && settings.Groups[i].ContentSource == QuarkContentSourceV2.Local)
                        localGroups++;
                }
                if (localGroups == 0)
                    lines.Add("注意：当前没有任何 Local 分组，StreamingAssets 里不会有包体；请把组设为 Local，或改用 Remote Update 模式。");
            }
            else
            {
                var url = QuarkAssetPlayModeV2.GetRemoteUrl(settings);
                lines.Add("Remote Update 模式会先拉取：" + (string.IsNullOrEmpty(url) ? "<未配置>" : url));
                lines.Add("下载落到：" + Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME));
                lines.Add("本地调试可以点上面的 Use Local Remote Output，直接走 file://，不必起 http 服务。");
                lines.Add("注意：清单若开启 AES 加密，Settings 里的密钥必须与构建时一致。");
            }
            for (int i = 0; i < lines.Count; i++)
            {
                EditorGUI.HelpBox(new Rect(2f, y, width - 6f, 36f), lines[i], MessageType.None);
                y += 40f;
            }
        }

        static void DrawSection(ref float y, string title)
        {
            GUI.Label(new Rect(2f, y, 400f, 18f), title, EditorStyles.boldLabel);
            y += SECTION_HEIGHT;
        }

        void DrawReadOnly(ref float y, Rect fieldRect, string label, string value)
        {
            fieldRect.y = y;
            using (new EditorGUI.DisabledScope(true))
                EditorGUI.TextField(fieldRect, new GUIContent(label), value ?? string.Empty);
            y += ROW_HEIGHT + 2f;
        }
    }
}
