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
    /// 编辑器内调试（Play Mode）的入口；
    /// <para>提供三种模式：不打包（AssetDatabase）/ 本地构建产物（StreamingAssets）/ 先更新再加载（RemoteUpdate）。</para>
    /// <para>进入播放时会自动在场景里创建一个 <see cref="QuarkV2PlayModeHost"/>（可关闭），也可以手动挂到场景里。</para>
    /// </summary>
    [InitializeOnLoad]
    public static class QuarkAssetPlayModeV2
    {
        const string PREF_MODE = "QuarkAssetV2.PlayMode";
        const string PREF_AUTO_BOOTSTRAP = "QuarkAssetV2.AutoBootstrap";
        const string PREF_REMOTE_OVERRIDE = "QuarkAssetV2.RemoteUrlOverride";

        /// <summary>
        /// 播放模式 dataset 目录（可再生，已加入 .gitignore）
        /// </summary>
        public const string DATASET_FOLDER = QuarkAssetSettingsProviderV2.DATA_FOLDER + "/PlayMode";

        /// <summary>
        /// 播放模式 dataset 资产路径
        /// </summary>
        public const string DATASET_PATH = DATASET_FOLDER + "/QuarkAssetPlayModeDataset.asset";

        static QuarkAssetPlayModeV2()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>
        /// 当前调试模式
        /// </summary>
        public static QuarkV2PlayModeHost.PlayMode Mode
        {
            get { return (QuarkV2PlayModeHost.PlayMode)EditorPrefs.GetInt(PREF_MODE, 0); }
            set { EditorPrefs.SetInt(PREF_MODE, (int)value); }
        }

        /// <summary>
        /// 进入播放时是否自动挂载宿主
        /// </summary>
        public static bool AutoBootstrap
        {
            get { return EditorPrefs.GetBool(PREF_AUTO_BOOTSTRAP, true); }
            set { EditorPrefs.SetBool(PREF_AUTO_BOOTSTRAP, value); }
        }

        /// <summary>
        /// RemoteUpdate 模式的远端地址覆盖；
        /// 为空时使用 Settings 里的 RemoteLoadUrl。
        /// </summary>
        public static string RemoteUrlOverride
        {
            get { return EditorPrefs.GetString(PREF_REMOTE_OVERRIDE, string.Empty); }
            set { EditorPrefs.SetString(PREF_REMOTE_OVERRIDE, value ?? string.Empty); }
        }

        /// <summary>
        /// 取当前生效的远端地址
        /// </summary>
        /// <param name="settings">配置</param>
        /// <returns>远端 base url</returns>
        public static string GetRemoteUrl(QuarkAssetSettingsV2 settings)
        {
            var overrideUrl = RemoteUrlOverride;
            if (!string.IsNullOrEmpty(overrideUrl))
                return overrideUrl;
            return settings == null ? string.Empty : settings.GetExpandedRemoteLoadUrl();
        }

        /// <summary>
        /// 把远端发布目录转成本地 file:// 地址，方便不启 http 服务直接调试更新链路
        /// </summary>
        /// <param name="settings">配置</param>
        /// <returns>file:// 地址；目录不存在时返回空</returns>
        public static string GetLocalRemoteUrl(QuarkAssetSettingsV2 settings)
        {
            if (settings == null)
                return string.Empty;
            var path = QuarkAssetBuilderV2.GetRemoteOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot());
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                return string.Empty;
            return new Uri(path).AbsoluteUri.TrimEnd('/');
        }

        /// <summary>
        /// 根据 v2 分组生成（或更新）播放模式 dataset；
        /// <para>该资产只用于 AssetDatabase 模式，可再生，已加入 .gitignore。</para>
        /// </summary>
        /// <param name="settings">配置</param>
        /// <param name="error">错误信息</param>
        /// <returns>dataset；失败返回 null</returns>
        public static QuarkDataset EnsureDataset(QuarkAssetSettingsV2 settings, out string error)
        {
            error = string.Empty;
            if (settings == null)
            {
                error = "配置为空";
                return null;
            }
            EnsureFolder();
            var dataset = AssetDatabase.LoadAssetAtPath<QuarkDataset>(DATASET_PATH);
            if (dataset == null)
            {
                dataset = ScriptableObject.CreateInstance<QuarkDataset>();
                dataset.name = "QuarkAssetPlayModeDataset";
                AssetDatabase.CreateAsset(dataset, DATASET_PATH);
            }
            dataset.QuarkBundleInfoList.Clear();
            dataset.QuarkAssetExts.Clear();
            dataset.QuarkSceneList.Clear();

            var bundleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int g = 0; g < settings.Groups.Count; g++)
            {
                var group = settings.Groups[g];
                if (group == null || !group.IncludeInBuild)
                    continue;
                var bundleName = QuarkUtility.FormatAssetBundleName(group.GroupName);
                var index = 1;
                while (bundleNames.Contains(bundleName))
                {
                    bundleName = QuarkUtility.FormatAssetBundleName(group.GroupName) + "_" + index;
                    index++;
                }
                bundleNames.Add(bundleName);
                var bundleInfo = new QuarkBundleInfo
                {
                    BundleName = bundleName,
                    BundlePath = group.GroupName,
                    BundleKey = bundleName
                };
                long totalSize = 0;
                for (int e = 0; e < group.Entries.Count; e++)
                {
                    var entry = group.Entries[e];
                    if (entry == null || !entry.IsValid)
                        continue;
                    var type = entry.AssetType;
                    var size = entry.GetFileSize();
                    totalSize += size;
                    var objectInfo = new QuarkObjectInfo
                    {
                        ObjectName = entry.AssetName,
                        ObjectExtension = entry.AssetExtension,
                        ObjectPath = entry.AssetPath,
                        ObjectType = type == null ? string.Empty : type.FullName,
                        BundleName = bundleName,
                        ObjectSize = size,
                        ObjectFormatBytes = QuarkUtility.FormatBytes(size),
                        ObjectValid = true,
                        Address = entry.Address
                    };
                    bundleInfo.ObjectInfoList.Add(objectInfo);
                    if (entry.IsScene)
                        dataset.QuarkSceneList.Add(objectInfo);
                }
                bundleInfo.BundleSize = totalSize;
                bundleInfo.BundleFormatBytes = QuarkUtility.FormatBytes(totalSize);
                dataset.QuarkBundleInfoList.Add(bundleInfo);
            }
            if (dataset.QuarkBundleInfoList.Count == 0)
            {
                error = "没有任何参与构建的分组，无法生成 AssetDatabase 模式的 dataset";
                return null;
            }
            EditorUtility.SetDirty(dataset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return dataset;
        }

        /// <summary>
        /// 直接进入播放；宿主会在进入播放后自动挂载（需开启 AutoBootstrap）
        /// </summary>
        /// <param name="settings">配置</param>
        public static void EnterPlayMode(QuarkAssetSettingsV2 settings)
        {
            if (EditorApplication.isPlaying)
                return;
            if (settings == null)
            {
                QuarkUtility.LogError("[QuarkV2] 没有 QuarkAssetSettings，无法进入调试播放");
                return;
            }
            //AssetDatabase 模式必须在进入播放前把 dataset 生成好
            if (Mode == QuarkV2PlayModeHost.PlayMode.AssetDatabase)
            {
                string error;
                var dataset = EnsureDataset(settings, out error);
                if (dataset == null)
                {
                    QuarkUtility.LogError("[QuarkV2] 生成播放 dataset 失败：" + error);
                    return;
                }
            }
            AutoBootstrap = true;
            EditorApplication.isPlaying = true;
            QuarkUtility.LogInfo("[QuarkV2] 进入 Play Mode，模式：" + Mode);
        }

        /// <summary>
        /// 在当前场景里手动创建一个宿主（适合把调试入口随场景一起保存）
        /// </summary>
        /// <param name="settings">配置</param>
        /// <returns>宿主；失败返回 null</returns>
        public static QuarkV2PlayModeHost CreateHostInScene(QuarkAssetSettingsV2 settings)
        {
            if (settings == null)
                return null;
            var existing = UnityEngine.Object.FindObjectOfType<QuarkV2PlayModeHost>();
            if (existing != null)
            {
                QuarkUtility.LogWarning("[QuarkV2] 场景里已经有 QuarkV2PlayModeHost 了");
                return existing;
            }
            QuarkDataset dataset = null;
            if (Mode == QuarkV2PlayModeHost.PlayMode.AssetDatabase)
            {
                string error;
                dataset = EnsureDataset(settings, out error);
                if (dataset == null)
                {
                    QuarkUtility.LogError("[QuarkV2] 生成播放 dataset 失败：" + error);
                    return null;
                }
            }
            var go = new GameObject("[QuarkV2PlayModeHost]");
            var host = go.AddComponent<QuarkV2PlayModeHost>();
            host.Configure(Mode, dataset, settings.StreamingAssetsRelativePath, GetRemoteUrl(settings),
                settings.EncryptManifest ? settings.ManifestAesKey : string.Empty,
                settings.DownloadRetryCount, settings.MaxConcurrentDownloads, settings.VerifyLocalBundles);
            Undo.RegisterCreatedObjectUndo(go, "Create Quark v2 Play Mode Host");
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            return host;
        }

        static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                if (!AutoBootstrap)
                    return;
                var settings = LoadSettings();
                if (settings == null || Mode != QuarkV2PlayModeHost.PlayMode.AssetDatabase)
                    return;
                string error;
                if (EnsureDataset(settings, out error) == null)
                    QuarkUtility.LogError("[QuarkV2] 进入播放前生成 dataset 失败：" + error);
            }
            else if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (!AutoBootstrap)
                    return;
                if (UnityEngine.Object.FindObjectOfType<QuarkV2PlayModeHost>() != null)
                {
                    QuarkUtility.LogInfo("[QuarkV2] 场景里已有 QuarkV2PlayModeHost，跳过自动挂载");
                    return;
                }
                var settings = LoadSettings();
                if (settings == null)
                {
                    QuarkUtility.LogWarning("[QuarkV2] 找不到 QuarkAssetSettings，跳过自动挂载");
                    return;
                }
                QuarkDataset dataset = null;
                if (Mode == QuarkV2PlayModeHost.PlayMode.AssetDatabase)
                    dataset = AssetDatabase.LoadAssetAtPath<QuarkDataset>(DATASET_PATH);
                var go = new GameObject("[QuarkV2PlayModeHost]");
                var host = go.AddComponent<QuarkV2PlayModeHost>();
                host.Configure(Mode, dataset, settings.StreamingAssetsRelativePath, GetRemoteUrl(settings),
                    settings.EncryptManifest ? settings.ManifestAesKey : string.Empty,
                    settings.DownloadRetryCount, settings.MaxConcurrentDownloads, settings.VerifyLocalBundles);
                QuarkUtility.LogInfo("[QuarkV2] 已自动挂载 Play Mode 宿主，模式：" + Mode);
            }
        }

        static QuarkAssetSettingsV2 LoadSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings != null)
                return settings;
            var guids = AssetDatabase.FindAssets("t:QuarkAssetSettingsV2");
            for (int i = 0; i < guids.Length; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var found = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(path);
                if (found != null)
                    return found;
            }
            return null;
        }

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(QuarkAssetSettingsProviderV2.DATA_FOLDER))
                AssetDatabase.CreateFolder("Assets", "QuarkAssetData");
            if (!AssetDatabase.IsValidFolder(DATASET_FOLDER))
                AssetDatabase.CreateFolder(QuarkAssetSettingsProviderV2.DATA_FOLDER, "PlayMode");
        }
    }
}
