using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Quark.V2;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的「远端与更新」页签；
    /// <para>配置下载参数、查看运行期地址、用编辑器侧工具检查远端发布点。</para>
    /// <para>全部使用绝对布局：整个 v2 窗口都不建立 GUILayout 布局组。</para>
    /// </summary>
    public class QuarkAssetRemoteTabV2
    {
        const float ROW_HEIGHT = 20f;
        const float SECTION_HEIGHT = 22f;
        const float CONTENT_HEIGHT = 860f;

        QuarkAssetWindowV2 window;
        QuarkAssetSettingsV2 settings;
        Vector2 scroll;
        QuarkAssetRemoteInspectResultV2 inspectResult;
        bool inspecting;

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
            inspectResult = null;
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
            var contentRect = new Rect(0f, 0f, Mathf.Max(100f, viewRect.width - 18f), Mathf.Max(viewRect.height, CONTENT_HEIGHT));
            scroll = GUI.BeginScrollView(viewRect, scroll, contentRect);

            float y = 2f;
            var fieldRect = new Rect(2f, 0f, contentRect.width - 6f, ROW_HEIGHT);

            DrawSection(ref y, "Download");
            DrawIntField(ref y, fieldRect, "Retry Count", "单个包体下载失败后的重试次数", settings.DownloadRetryCount, value =>
            {
                settings.DownloadRetryCount = value;
                Dirty();
            });
            DrawIntField(ref y, fieldRect, "Timeout (s)", "单次下载超时时间", settings.DownloadTimeoutSeconds, value =>
            {
                settings.DownloadTimeoutSeconds = value;
                Dirty();
            });
            fieldRect.y = y;
            var concurrency = EditorGUI.IntSlider(fieldRect, new GUIContent("Max Concurrent", "最大并发下载数"), settings.MaxConcurrentDownloads, 1, 16);
            if (concurrency != settings.MaxConcurrentDownloads)
            {
                settings.MaxConcurrentDownloads = concurrency;
                Dirty();
            }
            y += ROW_HEIGHT + 2f;
            DrawToggle(ref y, fieldRect, "Verify Local Bundles", "对未变更的本地包体做 MD5 校验（可发现损坏/截断）", settings.VerifyLocalBundles, value =>
            {
                settings.VerifyLocalBundles = value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Delete Obsolete", "更新后删除清单中已不存在的包体", settings.DeleteObsoleteBundles, value =>
            {
                settings.DeleteObsoleteBundles = value;
                Dirty();
            });

            DrawSection(ref y, "Runtime Addresses");
            var baseUrl = settings.GetExpandedRemoteLoadUrl();
            DrawReadOnlyField(ref y, fieldRect, "Remote Base URL", baseUrl);
            DrawReadOnlyField(ref y, fieldRect, "Catalog", QuarkUtility.WebPathCombine(baseUrl, QuarkV2Constants.CATALOG_FILE_NAME));
            DrawReadOnlyField(ref y, fieldRect, "Catalog Hash", QuarkUtility.WebPathCombine(baseUrl, QuarkV2Constants.CATALOG_HASH_FILE_NAME));
            DrawReadOnlyField(ref y, fieldRect, "Persistent Root", Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME));
            DrawReadOnlyField(ref y, fieldRect, "Streaming Root", Path.Combine(Application.streamingAssetsPath, settings.StreamingAssetsRelativePath));

            if (GUI.Button(new Rect(2f, y, 220f, 22f), "Copy Runtime Settings Code"))
            {
                GUIUtility.systemCopyBuffer = BuildRuntimeSnippet();
                window.ShowNotification(new GUIContent("启动配置代码已复制到剪贴板"));
            }
            if (GUI.Button(new Rect(228f, y, 170f, 22f), "Open Streaming Folder"))
            {
                var path = Path.Combine(QuarkAssetBuilderV2.GetProjectRoot(), "Assets/StreamingAssets", settings.StreamingAssetsRelativePath);
                QuarkAssetEditorUtilityV2.OpenFolder(Path.GetFullPath(path));
            }
            if (GUI.Button(new Rect(404f, y, 170f, 22f), "Open Persistent Folder"))
            {
                QuarkAssetEditorUtilityV2.OpenFolder(Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME));
            }
            y += 28f;

            DrawSection(ref y, "Remote Check");
            EditorGUI.HelpBox(new Rect(2f, y, contentRect.width - 6f, 36f),
                "点击下方按钮会同步下载远端的 QuarkManifest.hash / QuarkManifest.json，并与本地发布目录比对，同时校验发布目录里的文件 MD5。", MessageType.None);
            y += 40f;
            using (new EditorGUI.DisabledScope(inspecting))
            {
                if (GUI.Button(new Rect(2f, y, 170f, 24f), inspecting ? "Checking..." : "Check Remote Now"))
                    RunInspect();
            }
            if (GUI.Button(new Rect(178f, y, 110f, 24f), "Clear Result"))
            {
                inspectResult = null;
                window.Repaint();
            }
            y += 30f;

            if (inspectResult != null)
            {
                if (!inspectResult.Success)
                {
                    EditorGUI.HelpBox(new Rect(2f, y, contentRect.width - 6f, 36f), inspectResult.Error, MessageType.Error);
                    y += 40f;
                }
                else
                {
                    var builder = new StringBuilder();
                    for (int i = 0; i < inspectResult.Lines.Count; i++)
                        builder.AppendLine(inspectResult.Lines[i]);
                    var areaRect = new Rect(2f, y, contentRect.width - 6f, 260f);
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUI.TextArea(areaRect, builder.ToString());
                    y += 264f;
                }
            }

            GUI.EndScrollView();
        }

        #region 绘制原语

        static void DrawSection(ref float y, string title)
        {
            GUI.Label(new Rect(2f, y, 400f, 18f), title, EditorStyles.boldLabel);
            y += SECTION_HEIGHT;
        }

        void DrawReadOnlyField(ref float y, Rect fieldRect, string label, string value)
        {
            fieldRect.y = y;
            using (new EditorGUI.DisabledScope(true))
                EditorGUI.TextField(fieldRect, new GUIContent(label), value ?? string.Empty);
            y += ROW_HEIGHT + 2f;
        }

        void DrawIntField(ref float y, Rect fieldRect, string label, string tooltip, int value, Action<int> onChanged)
        {
            fieldRect.y = y;
            var newValue = EditorGUI.IntField(fieldRect, new GUIContent(label, tooltip), value);
            if (newValue != value)
                onChanged(newValue);
            y += ROW_HEIGHT + 2f;
        }

        void DrawToggle(ref float y, Rect fieldRect, string label, string tooltip, bool value, Action<bool> onChanged)
        {
            fieldRect.y = y;
            var newValue = EditorGUI.Toggle(fieldRect, new GUIContent(label, tooltip), value);
            if (newValue != value)
                onChanged(newValue);
            y += ROW_HEIGHT + 2f;
        }

        #endregion

        void RunInspect()
        {
            inspecting = true;
            try
            {
                inspectResult = QuarkAssetRemoteCheckerV2.Inspect(settings);
            }
            catch (Exception e)
            {
                inspectResult = new QuarkAssetRemoteInspectResultV2 { Error = e.Message };
            }
            finally
            {
                inspecting = false;
                window.Repaint();
            }
        }

        string BuildRuntimeSnippet()
        {
            var builder = new StringBuilder();
            builder.AppendLine("// QuarkAsset v2 启动配置（由编辑器生成）");
            builder.AppendLine("var settings = Quark.V2.QuarkV2UpdateSettings.CreateDefault();");
            builder.AppendLine("settings.RemoteUrl = \"" + settings.GetExpandedRemoteLoadUrl() + "\";");
            builder.AppendLine("settings.RetryCount = " + settings.DownloadRetryCount + ";");
            builder.AppendLine("settings.TimeoutSeconds = " + settings.DownloadTimeoutSeconds + ";");
            builder.AppendLine("settings.MaxConcurrentDownloads = " + settings.MaxConcurrentDownloads + ";");
            builder.AppendLine("settings.VerifyLocalBundles = " + (settings.VerifyLocalBundles ? "true" : "false") + ";");
            builder.AppendLine("settings.DeleteObsoleteBundles = " + (settings.DeleteObsoleteBundles ? "true" : "false") + ";");
            if (settings.EncryptManifest)
                builder.AppendLine("settings.AesKey = \"" + settings.ManifestAesKey + "\";");
            builder.AppendLine("var updater = new Quark.V2.QuarkV2UpdateManager(settings);");
            builder.AppendLine("updater.OnCheckCompleted += plan => { /* plan.HasDownload / plan.TotalDownloadSize */ };");
            builder.AppendLine("updater.OnUpdateCompleted += result => { /* result.Success */ };");
            builder.AppendLine("updater.CheckForUpdates();");
            return builder.ToString();
        }

        void Dirty()
        {
            EditorUtility.SetDirty(settings);
            window.Repaint();
        }
    }
}
