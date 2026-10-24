using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 主窗口的持久化数据
    /// </summary>
    [Serializable]
    public class QuarkAssetWindowDataV2
    {
        /// <summary>
        /// 当前页签
        /// </summary>
        public int SelectedTabIndex;
        /// <summary>
        /// 上次使用的配置文件路径
        /// </summary>
        public string SettingsPath = string.Empty;
    }

    /// <summary>
    /// QuarkAsset v2 主窗口；
    /// <para>布局继承 v1：上方页签 + 配置资产字段（刷新/新建/保存）+ 页签内容。</para>
    /// <para>页签：Asset Groups（左组右对象）/ Build / Remote &amp; Update。</para>
    /// </summary>
    public class QuarkAssetWindowV2 : EditorWindow
    {
        const string WINDOW_DATA_FILE_NAME = "QuarkAsset_V2_WindowData.json";

        readonly string[] tabArray = { "Asset Groups", "Build", "Play Mode", "Remote & Update" };
        QuarkAssetGroupTabV2 groupTab;
        QuarkAssetBuildTabV2 buildTab;
        QuarkAssetPlayModeTabV2 playTab;
        QuarkAssetRemoteTabV2 remoteTab;
        QuarkAssetSettingsV2 settings;
        QuarkAssetSettingsV2 appliedSettings;
        double nextInitializeRetry;
        QuarkAssetWindowDataV2 windowData;
        Texture2D refreshIcon;
        Texture2D createAddNewIcon;
        Texture2D saveActiveIcon;

        /// <summary>
        /// 打开窗口
        /// </summary>
        [MenuItem("Window/QuarkAsset/V2/QuarkAsset", false, 1)]
        public static void OpenWindow()
        {
            var window = GetWindow<QuarkAssetWindowV2>();
            window.titleContent = new GUIContent("QuarkAsset v2");
            window.minSize = new Vector2(1000f, 560f);
            window.Show();
        }

        /// <summary>
        /// 用指定的配置打开窗口
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        public static void OpenWindow(QuarkAssetSettingsV2 assetsSettings)
        {
            OpenWindow();
            var window = GetWindow<QuarkAssetWindowV2>();
            window.SetSettings(assetsSettings);
        }

        void OnEnable()
        {
            try
            {
                Initialize();
            }
            catch (Exception e)
            {
                //域重载/资产导入期间可能拿不到样式或资产；清空状态，等下一次 OnGUI 重试
                Debug.LogWarning("[QuarkV2] 窗口初始化失败，将在下次绘制时重试：" + e);
                nextInitializeRetry = EditorApplication.timeSinceStartup + 1.0;
                groupTab = null;
                buildTab = null;
                playTab = null;
                remoteTab = null;
            }
        }

        /// <summary>
        /// 初始化窗口状态；可重复调用（域重载后、或首次绘制时兜底）
        /// </summary>
        void Initialize()
        {
            if (windowData == null)
            {
                try
                {
                    windowData = QuarkEditorUtility.GetData<QuarkAssetWindowDataV2>(WINDOW_DATA_FILE_NAME);
                }
                catch
                {
                    windowData = null;
                }
            }
            if (windowData == null)
            {
                windowData = new QuarkAssetWindowDataV2();
                QuarkEditorUtility.SaveData(WINDOW_DATA_FILE_NAME, windowData);
            }
            groupTab = new QuarkAssetGroupTabV2();
            buildTab = new QuarkAssetBuildTabV2();
            playTab = new QuarkAssetPlayModeTabV2();
            remoteTab = new QuarkAssetRemoteTabV2();
            groupTab.OnEnable(this);
            buildTab.OnEnable(this);
            playTab.OnEnable(this);
            remoteTab.OnEnable(this);
            refreshIcon = QuarkEditorUtility.GetRefreshIcon();
            createAddNewIcon = QuarkEditorUtility.GetCreateAddNewIcon();
            saveActiveIcon = QuarkEditorUtility.GetSaveActiveIcon();
            settings = LoadSettings(windowData.SettingsPath) ?? LoadSettings(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            appliedSettings = null;
            ApplySettings();
        }

        /// <summary>
        /// 从磁盘加载配置资产；域重载刚结束时可能暂时加载不到，返回 null 由调用方重试
        /// </summary>
        static QuarkAssetSettingsV2 LoadSettings(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            try
            {
                return AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(path);
            }
            catch
            {
                return null;
            }
        }
        void OnDisable()
        {
            if (groupTab != null)
                groupTab.OnDisable();
            SaveWindowData();
        }

        void OnGUI()
        {
            //域重载后 OnEnable 可能因资产/样式未就绪而失败，这里做一次兜底重试
            if ((windowData == null || groupTab == null || buildTab == null || playTab == null || remoteTab == null)
                && EditorApplication.timeSinceStartup >= nextInitializeRetry)
            {
                try
                {
                    Initialize();
                    nextInitializeRetry = 0.0;
                }
                catch (Exception e)
                {
                    nextInitializeRetry = EditorApplication.timeSinceStartup + 2.0;
                    Debug.LogWarning("[QuarkV2] 窗口初始化重试失败：" + e);
                    groupTab = null;
                    buildTab = null;
                    playTab = null;
                    remoteTab = null;
                }
            }
            if (windowData == null)
                windowData = new QuarkAssetWindowDataV2();
            if (groupTab == null || buildTab == null || playTab == null || remoteTab == null)
            {
                EditorGUI.HelpBox(new Rect(4f, 4f, Mathf.Max(100f, position.width - 8f), 40f), "QuarkAsset v2 窗口初始化失败，请重新打开窗口。", MessageType.Error);
                return;
            }
            if (settings == null)
            {
                var loaded = LoadSettings(windowData.SettingsPath);
                if (loaded == null && windowData.SettingsPath != QuarkAssetSettingsProviderV2.SETTINGS_PATH)
                    loaded = LoadSettings(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
                if (loaded != null)
                {
                    settings = loaded;
                    appliedSettings = null;
                    ApplySettings();
                }
                else if (appliedSettings != null)
                {
                    //配置资产正在重导入/已被删除：先清空页签，避免页签继续访问已销毁的对象
                    appliedSettings = null;
                    groupTab.SetSettings(null);
                    buildTab.SetSettings(null);
                    playTab.SetSettings(null);
                    remoteTab.SetSettings(null);
                }
            }
            if (windowData.SelectedTabIndex < 0 || windowData.SelectedTabIndex >= tabArray.Length)
                windowData.SelectedTabIndex = 0;

            //整个窗口使用绝对布局：不建立 GUILayout 布局组，避免 Layout/Repaint 控件数不一致的异常
            var fullRect = new Rect(0f, 0f, position.width, position.height);
            float y = 2f;

            var newTab = GUI.Toolbar(new Rect(0f, y, fullRect.width, 21f), windowData.SelectedTabIndex, tabArray);
            if (newTab != windowData.SelectedTabIndex)
            {
                windowData.SelectedTabIndex = newTab;
                SaveWindowData();
                GUI.FocusControl(null);
            }
            y += 21f + 6f;

            //配置资产 + 刷新 / 新建 / 保存
            const float iconWidth = QuarkEditorConstant.ICON_WIDTH;
            var buttonsWidth = iconWidth * 3f + 10f;
            var fieldRect = new Rect(2f, y, Mathf.Max(80f, fullRect.width - buttonsWidth - 10f), 18f);
            var newSettings = (QuarkAssetSettingsV2)EditorGUI.ObjectField(fieldRect, "QuarkAssetSettings", settings, typeof(QuarkAssetSettingsV2), false);
            if (newSettings != settings)
            {
                settings = newSettings;
                ApplySettings();
            }
            var buttonRect = new Rect(fieldRect.xMax + 4f, y, iconWidth, 18f);
            if (DrawIconButton(buttonRect, refreshIcon, "R"))
            {
                AssetDatabase.Refresh();
                ApplySettings();
                groupTab.Refresh();
            }
            buttonRect.x += iconWidth + 2f;
            if (DrawIconButton(buttonRect, createAddNewIcon, "+"))
            {
                settings = QuarkAssetSettingsProviderV2.GetOrCreateSettings();
                ApplySettings();
                QuarkAssetSettingsProviderV2.PingSettings(settings);
            }
            buttonRect.x += iconWidth + 2f;
            if (DrawIconButton(buttonRect, saveActiveIcon, "S", "保存当前修改（Settings / 分组 / 条目）"))
            {
                SaveAll();
                ShowNotification(new GUIContent("已保存"));
            }
            y += 18f + 6f;

            var contentRect = new Rect(0f, y, fullRect.width, Mathf.Max(60f, fullRect.height - y));
            switch (windowData.SelectedTabIndex)
            {
                case 0:
                    groupTab.OnGUI(contentRect);
                    break;
                case 1:
                    buildTab.OnGUI(contentRect);
                    break;
                case 2:
                    playTab.OnGUI(contentRect);
                    break;
                case 3:
                    remoteTab.OnGUI(contentRect);
                    break;
            }
        }
        /// <summary>
        /// 设置当前配置
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        public void SetSettings(QuarkAssetSettingsV2 assetsSettings)
        {
            settings = assetsSettings;
            ApplySettings();
            Repaint();
        }

        /// <summary>
        /// <summary>
        /// 分组资产被外部删除/恢复后，刷新左侧分组树
        /// </summary>
        public void RefreshGroups()
        {
            if (groupTab == null)
                return;
            if (settings != null && settings.RemoveMissingGroups() > 0)
                QuarkAssetSettingsProviderV2.SaveDeferred(settings);
            groupTab.Refresh();
            Repaint();
        }
        /// 执行构建（供页签按钮调用）
        /// </summary>
        public void BuildAssets()
        {
            if (settings == null)
            {
                ShowNotification(new GUIContent("请先创建或指定 QuarkAssetSettings"));
                return;
            }
            QuarkAssetBuildResultV2 result;
            try
            {
                result = QuarkAssetBuilderV2.Build(settings);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ShowNotification(new GUIContent("构建异常：" + e.Message));
                return;
            }
            buildTab.OnBuildFinished(result);
            //构建过程中若发生过资产刷新，settings 里的分组引用可能变成“假空”，这里做一次自愈
            ReloadSettingsIfNeeded();
            groupTab.Refresh();
            if (result.Success)
            {
                ShowNotification(new GUIContent(result.GetSummary()));
                QuarkUtility.LogInfo(result.GetSummary());
            }
            else
            {
                ShowNotification(new GUIContent("构建失败：" + result.Error));
                QuarkUtility.LogError(result.GetSummary());
                for (int i = 0; i < result.Errors.Count; i++)
                    QuarkUtility.LogError(result.Errors[i]);
            }
            Repaint();
        }

        /// <summary>
        /// 如果分组引用失效（资产刷新导致），重新从磁盘加载配置资产并重新绑定页签
        /// </summary>
        void ReloadSettingsIfNeeded()
        {
            if (settings == null)
                return;
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                if (settings.Groups[i] != null)
                    continue;
                var path = AssetDatabase.GetAssetPath(settings);
                if (string.IsNullOrEmpty(path))
                    return;
                //强制重导入：构建过程会让分组资产重新导入，内存里的引用会变成“假空”，
                //只有从磁盘重新导入配置资产才能恢复引用。
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var fresh = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(path);
                fresh = fresh ?? settings;
                settings = fresh;
                appliedSettings = null;
                ApplySettings();
                return;
            }
        }

        /// <summary>
        /// 绘制图标按钮；找不到内置图标时退回文字，避免传入空贴图
        /// </summary>
        static bool DrawIconButton(Rect rect, Texture2D icon, string fallback, string tooltip = null)
        {
            if (icon != null)
                return GUI.Button(rect, new GUIContent(icon, tooltip));
            return GUI.Button(rect, new GUIContent(fallback, tooltip));
        }

        void ApplySettings()
        {
            if (appliedSettings == settings)
                return;
            if (settings != null && settings.RemoveMissingGroups() > 0)
                QuarkAssetSettingsProviderV2.SaveDeferred(settings);
            appliedSettings = settings;
            groupTab.SetSettings(settings);
            buildTab.SetSettings(settings);
            playTab.SetSettings(settings);
            remoteTab.SetSettings(settings);
            windowData.SettingsPath = settings == null ? string.Empty : AssetDatabase.GetAssetPath(settings);
            SaveWindowData();
            Repaint();
        }

        void SaveAll()
        {
            if (settings == null)
                return;
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                if (settings.Groups[i] != null)
                    EditorUtility.SetDirty(settings.Groups[i]);
            }
            settings.SaveSettings();
            SaveWindowData();
            AssetDatabase.SaveAssets();
        }

        void SaveWindowData()
        {
            if (windowData == null)
                return;
            QuarkEditorUtility.SaveData(WINDOW_DATA_FILE_NAME, windowData);
        }
    }

    /// <summary>
    /// v2 的菜单入口
    /// </summary>
    public static class QuarkAssetMenuV2
    {
        /// <summary>
        /// 创建/定位配置资产
        /// </summary>
        [MenuItem("Window/QuarkAsset/V2/Create Or Select Settings", false, 100)]
        public static void CreateOrSelectSettings()
        {
            var settings = QuarkAssetSettingsProviderV2.GetOrCreateSettings();
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }

        /// <summary>
        /// 构建当前配置
        /// </summary>
        [MenuItem("Window/QuarkAsset/V2/Build/Build AssetBundles", false, 101)]
        public static void BuildAssetBundles()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings == null)
            {
                QuarkUtility.LogError("找不到配置资产：" + QuarkAssetSettingsProviderV2.SETTINGS_PATH);
                return;
            }
            var result = QuarkAssetBuilderV2.Build(settings);
            if (result.Success)
                QuarkUtility.LogInfo(result.GetSummary());
            else
                QuarkUtility.LogError(result.GetSummary());
        }

        /// <summary>
        /// 打开随包产物目录
        /// </summary>
        [MenuItem("Window/QuarkAsset/V2/Build/Open Local Output", false, 120)]
        public static void OpenLocalOutput()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings == null)
                return;
            QuarkAssetEditorUtilityV2.OpenFolder(QuarkAssetBuilderV2.GetLocalOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot()));
        }

        /// <summary>
        /// 打开远端产物目录
        /// </summary>
        [MenuItem("Window/QuarkAsset/V2/Build/Open Remote Output", false, 121)]
        public static void OpenRemoteOutput()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings == null)
                return;
            QuarkAssetEditorUtilityV2.OpenFolder(QuarkAssetBuilderV2.GetRemoteOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot()));
        }

        /// <summary>
        /// 把当前选中的资源加入指定分组（通过菜单快速操作）
        /// </summary>
        [MenuItem("Assets/QuarkAsset V2/Add Selection To Group", false, 2000)]
        public static void AddSelectionToGroup()
        {
            var settings = AssetDatabase.LoadAssetAtPath<QuarkAssetSettingsV2>(QuarkAssetSettingsProviderV2.SETTINGS_PATH);
            if (settings == null)
            {
                QuarkUtility.LogError("找不到配置资产，请先执行 Tools/QuarkAsset v2/Create Or Select Settings");
                return;
            }
            var guids = Selection.assetGUIDs;
            if (guids.Length == 0)
            {
                QuarkUtility.LogWarning("没有选中的资源");
                return;
            }
            var group = new List<QuarkAssetGroupV2>(settings.Groups).Count > 0 ? settings.Groups[0] : null;
            if (group == null)
            {
                group = QuarkAssetSettingsProviderV2.CreateGroup(settings, "New Group");
                if (group == null)
                    return;
            }
            var added = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                if (settings.FindGroupByGuid(guids[i], out var existing) != null)
                    continue;
                if (group.AddEntry(guids[i], AssetDatabase.GUIDToAssetPath(guids[i])))
                    added++;
            }
            EditorUtility.SetDirty(group);
            settings.SaveSettings();
            AssetDatabase.SaveAssets();
            QuarkUtility.LogInfo(string.Format("已把 {0} 个资源加入分组 {1}", added, group.GroupName));
        }

        [MenuItem("Assets/QuarkAsset V2/Add Selection To Group", true)]
        public static bool ValidateAddSelectionToGroup()
        {
            return Selection.assetGUIDs != null && Selection.assetGUIDs.Length > 0;
        }
    }
}
