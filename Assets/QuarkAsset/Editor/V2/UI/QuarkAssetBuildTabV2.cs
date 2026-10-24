using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的「构建」页签；
    /// <para>包含版本号、压缩、输出路径、远端清单与加密设置，以及构建按钮与最近一次构建结果。</para>
    /// <para>全部使用绝对布局：整个 v2 窗口都不建立 GUILayout 布局组，避免 Layout/Repaint 控件数不一致的异常。</para>
    /// </summary>
    public class QuarkAssetBuildTabV2
    {
        const float ROW_HEIGHT = 20f;
        const float SECTION_HEIGHT = 22f;
        const float CONTENT_HEIGHT = 1560f;

        QuarkAssetWindowV2 window;
        QuarkAssetSettingsV2 settings;
        Vector2 scroll;
        QuarkAssetBuildResultV2 lastResult;
        List<string> validationErrors = new List<string>();
        List<string> validationWarnings = new List<string>();
        bool validationDirty = true;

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
            validationDirty = true;
        }

        /// <summary>
        /// 构建结束回调
        /// </summary>
        /// <param name="result">构建结果</param>
        public void OnBuildFinished(QuarkAssetBuildResultV2 result)
        {
            lastResult = result;
            validationDirty = true;
            if (result != null && result.Success)
                scroll = Vector2.zero;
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
            if (validationDirty)
            {
                validationErrors.Clear();
                validationWarnings.Clear();
                settings.ValidateForBuild(validationErrors, validationWarnings);
                validationDirty = false;
            }

            var viewRect = new Rect(rect.x, rect.y, rect.width, rect.height);
            var contentHeight = Mathf.Max(viewRect.height, CONTENT_HEIGHT);
            var contentRect = new Rect(0f, 0f, Mathf.Max(100f, viewRect.width - 18f), contentHeight);
            scroll = GUI.BeginScrollView(viewRect, scroll, contentRect);

            float y = 2f;
            var fieldRect = new Rect(2f, 0f, contentRect.width - 6f, ROW_HEIGHT);

            DrawSection(ref y, "Config");
            DrawReadOnlyField(ref y, fieldRect, "Settings Asset", AssetDatabase.GetAssetPath(settings));
            var pingRect = new Rect(2f, y, 140f, 18f);
            if (GUI.Button(pingRect, "Ping Settings Asset"))
                QuarkAssetSettingsProviderV2.PingSettings(settings);
            GUI.Label(new Rect(pingRect.xMax + 8f, y, Mathf.Max(40f, contentRect.width - pingRect.width - 16f), 18f),
                "构建配置保存在上面的 .asset 中，随工程提交到 git；命令行构建读取同一份配置。", EditorStyles.miniLabel);
            y += ROW_HEIGHT + 4f;

            DrawSection(ref y, "Version");
            DrawTextField(ref y, fieldRect, "Build Version", "玩家可见版本号，例如 1.0.3", settings.BuildVersion, value =>
            {
                settings.BuildVersion = value;
                Dirty();
            });
            DrawIntField(ref y, fieldRect, "Internal Build", "内部构建号；热更时用于判断版本先后", settings.InternalBuildVersion, value =>
            {
                settings.InternalBuildVersion = value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Auto Increment", "构建成功后内部构建号 +1", settings.AutoIncrementInternalVersion, value =>
            {
                settings.AutoIncrementInternalVersion = value;
                Dirty();
            });

            DrawSection(ref y, "Build");
            DrawEnumField(ref y, fieldRect, "Build Target", "产物平台", settings.TargetPlatform, value =>
            {
                settings.TargetPlatform = (BuildTarget)value;
                Dirty();
            });
            DrawEnumField(ref y, fieldRect, "Compression", "AssetBundle 压缩方式（整次构建统一）", settings.Compression, value =>
            {
                settings.Compression = (Quark.AssetBundleCompressType)value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Clean Build", "构建前清空中间目录与输出目录", settings.CleanBuild, value =>
            {
                settings.CleanBuild = value;
                Dirty();
            });
            DrawTextField(ref y, fieldRect, "Staging Path", "中间产物目录；支持 [BuildTarget]", settings.StagingBuildPath, value =>
            {
                settings.StagingBuildPath = value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Copy To StreamingAssets", "随包资源输出到 StreamingAssets", settings.CopyToStreamingAssets, value =>
            {
                settings.CopyToStreamingAssets = value;
                Dirty();
            });
            DrawTextField(ref y, fieldRect, "Streaming Relative", "StreamingAssets 下的子目录；不能为空", settings.StreamingAssetsRelativePath, value =>
            {
                settings.StreamingAssetsRelativePath = value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Clear Streaming Target", "复制前清空目标目录", settings.ClearStreamingAssetsDestination, value =>
            {
                settings.ClearStreamingAssetsDestination = value;
                Dirty();
            });
            DrawReadOnlyField(ref y, fieldRect, "Local Output", GetLocalPreview());
            DrawReadOnlyField(ref y, fieldRect, "Staging", GetStagingPreview());

            DrawSection(ref y, "Remote");
            DrawToggle(ref y, fieldRect, "Build Remote Catalog", "生成远端发布目录（含清单与远端包体）", settings.BuildRemoteCatalog, value =>
            {
                settings.BuildRemoteCatalog = value;
                Dirty();
            });
            DrawTextField(ref y, fieldRect, "Remote Build Path", "远端产物目录（工程相对），例如 ServerData/[BuildTarget]", settings.RemoteBuildPath, value =>
            {
                settings.RemoteBuildPath = value;
                Dirty();
            });
            DrawTextField(ref y, fieldRect, "Remote Load URL", "运行期 base url，例如 https://cdn.xxx/quark/[BuildTarget]", settings.RemoteLoadUrl, value =>
            {
                settings.RemoteLoadUrl = value;
                Dirty();
            });
            DrawToggle(ref y, fieldRect, "Encrypt Manifest", "对清单做 AES 加密", settings.EncryptManifest, value =>
            {
                settings.EncryptManifest = value;
                Dirty();
            });
            using (new EditorGUI.DisabledScope(!settings.EncryptManifest))
            {
                DrawTextField(ref y, fieldRect, "AES Key", "UTF-8 长度必须是 16/24/32", settings.ManifestAesKey, value =>
                {
                    settings.ManifestAesKey = value;
                    Dirty();
                });
            }
            DrawReadOnlyField(ref y, fieldRect, "Resolved URL", settings.GetExpandedRemoteLoadUrl());

            DrawSection(ref y, "Validation");
            if (validationErrors.Count == 0 && validationWarnings.Count == 0)
            {
                EditorGUI.HelpBox(new Rect(2f, y, contentRect.width - 6f, 36f), "配置校验通过。", MessageType.Info);
                y += 40f;
            }
            for (int i = 0; i < validationErrors.Count; i++)
            {
                EditorGUI.HelpBox(new Rect(2f, y, contentRect.width - 6f, 36f), validationErrors[i], MessageType.Error);
                y += 40f;
            }
            for (int i = 0; i < validationWarnings.Count; i++)
            {
                EditorGUI.HelpBox(new Rect(2f, y, contentRect.width - 6f, 36f), validationWarnings[i], MessageType.Warning);
                y += 40f;
            }

            DrawSection(ref y, "Actions");
            if (GUI.Button(new Rect(2f, y, 200f, 30f), string.Format("Build  {0} ({1})", settings.BuildVersion, settings.InternalBuildVersion)))
                window.BuildAssets();
            if (GUI.Button(new Rect(208f, y, 150f, 30f), "Open Local Output"))
                QuarkAssetEditorUtilityV2.OpenFolder(GetLocalPreview());
            if (GUI.Button(new Rect(364f, y, 160f, 30f), "Open Remote Output"))
                QuarkAssetEditorUtilityV2.OpenFolder(GetRemotePreview());
            y += 34f;
            GUI.Label(new Rect(2f, y, contentRect.width - 6f, ROW_HEIGHT),
                "命令行入口：-executeMethod Quark.Editor.V2.QuarkAssetCI.Build（见 Tools/QuarkAssetBuild.ps1、Jenkinsfile）", EditorStyles.miniLabel);
            y += ROW_HEIGHT;
            if (GUI.Button(new Rect(2f, y, 160f, 22f), "Copy CI Command"))
            {
                GUIUtility.systemCopyBuffer = BuildCiCommand();
                window.ShowNotification(new GUIContent("CI 构建命令已复制到剪贴板"));
            }
            if (GUI.Button(new Rect(168f, y, 150f, 22f), "Open Build Report"))
                QuarkAssetEditorUtilityV2.OpenFolder(QuarkAssetBuilderV2.ReportFolder);
            y += 26f;

            DrawLastResult(ref y, contentRect.width - 6f);

            GUI.EndScrollView();
        }

        #region 绘制原语

        static void DrawSection(ref float y, string title)
        {
            GUI.Label(new Rect(2f, y, 400f, 18f), title, EditorStyles.boldLabel);
            y += SECTION_HEIGHT;
        }

        void DrawTextField(ref float y, Rect fieldRect, string label, string tooltip, string value, Action<string> onChanged)
        {
            fieldRect.y = y;
            var newValue = EditorGUI.TextField(fieldRect, new GUIContent(label, tooltip), value);
            if (newValue != value)
                onChanged(newValue);
            y += ROW_HEIGHT + 2f;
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

        void DrawEnumField(ref float y, Rect fieldRect, string label, string tooltip, Enum value, Action<Enum> onChanged)
        {
            fieldRect.y = y;
            var newValue = EditorGUI.EnumPopup(fieldRect, new GUIContent(label, tooltip), value);
            if (!Equals(newValue, value))
                onChanged(newValue);
            y += ROW_HEIGHT + 2f;
        }

        #endregion

        void DrawLastResult(ref float y, float width)
        {
            if (lastResult == null)
            {
                if (settings.LastInternalBuildVersion > 0)
                {
                    GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), "Last Build", EditorStyles.boldLabel);
                    y += ROW_HEIGHT;
                    GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), string.Format("{0} ({1})  {2}  {3}",
                        settings.LastBuildVersion, settings.LastInternalBuildVersion, settings.LastBuildTime,
                        QuarkUtility.FormatBytes(settings.LastBuildTotalSize)), EditorStyles.miniLabel);
                    y += ROW_HEIGHT;
                }
                return;
            }
            GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), "Last Build", EditorStyles.boldLabel);
            y += ROW_HEIGHT;
            if (lastResult.Success)
            {
                EditorGUI.HelpBox(new Rect(2f, y, width, 36f), lastResult.GetSummary(), MessageType.Info);
                y += 40f;
                GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), "Local: " + lastResult.LocalOutputPath, EditorStyles.miniLabel);
                y += ROW_HEIGHT;
                if (!string.IsNullOrEmpty(lastResult.RemoteOutputPath))
                {
                    GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), "Remote: " + lastResult.RemoteOutputPath, EditorStyles.miniLabel);
                    y += ROW_HEIGHT;
                }
                for (int i = 0; i < lastResult.Warnings.Count; i++)
                {
                    EditorGUI.HelpBox(new Rect(2f, y, width, 36f), lastResult.Warnings[i], MessageType.Warning);
                    y += 40f;
                }
                for (int i = 0; i < lastResult.Bundles.Count; i++)
                {
                    var bundle = lastResult.Bundles[i];
                    GUI.Label(new Rect(2f, y, width, ROW_HEIGHT), string.Format("{0}  {1}  {2}  {3}",
                        bundle.FinalKey,
                        bundle.GroupName,
                        QuarkUtility.FormatBytes(bundle.Size),
                        bundle.FileHash), EditorStyles.miniLabel);
                    y += ROW_HEIGHT;
                }
            }
            else
            {
                EditorGUI.HelpBox(new Rect(2f, y, width, 36f), "构建失败：" + lastResult.Error, MessageType.Error);
                y += 40f;
                for (int i = 0; i < lastResult.Errors.Count; i++)
                {
                    EditorGUI.HelpBox(new Rect(2f, y, width, 36f), lastResult.Errors[i], MessageType.Error);
                    y += 40f;
                }
            }
        }

        /// <summary>
        /// 生成与当前配置一致的 CI 构建命令（可粘到 Jenkins / 本地终端）
        /// </summary>
        /// <returns>命令行字符串</returns>
        string BuildCiCommand()
        {
            var unity = EditorApplication.applicationPath;
            var project = QuarkAssetBuilderV2.GetProjectRoot();
            return string.Format(
                "\"{0}\" -batchmode -nographics -quit -projectPath \"{1}\" -executeMethod Quark.Editor.V2.QuarkAssetCI.Build -logFile \"{1}/quark-build.log\" -quarkTarget {2} -quarkVersion {3} -quarkInternalVersion {4}",
                unity, project, settings.TargetPlatform, settings.BuildVersion, settings.InternalBuildVersion);
        }

        string GetLocalPreview()
        {
            try
            {
                return QuarkAssetBuilderV2.GetLocalOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot());
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        string GetRemotePreview()
        {
            return QuarkAssetBuilderV2.GetRemoteOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot());
        }

        string GetStagingPreview()
        {
            return Path.GetFullPath(Path.Combine(QuarkAssetBuilderV2.GetProjectRoot(), settings.ExpandPath(settings.StagingBuildPath)));
        }

        void Dirty()
        {
            validationDirty = true;
            //延迟写盘：配置改动立刻进入 .asset（可被 git 跟踪），但不在 OnGUI 中逐帧保存
            QuarkAssetSettingsProviderV2.SaveDeferred(settings);
            window.Repaint();
        }
    }
}
