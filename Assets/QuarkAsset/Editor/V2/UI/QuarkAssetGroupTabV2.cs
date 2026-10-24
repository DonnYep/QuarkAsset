using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 分组页签的窗口缓存
    /// </summary>
    [Serializable]
    public class QuarkAssetGroupTabDataV2
    {
        /// <summary>
        /// 左右分栏比例
        /// </summary>
        public float SplitterPercent = 0.44f;
        /// <summary>
        /// 上次选中的分组（资产路径）
        /// </summary>
        public string SelectedGroupPath = string.Empty;
        /// <summary>
        /// 分组搜索内容
        /// </summary>
        public string GroupSearch = string.Empty;
        /// <summary>
        /// 条目搜索内容
        /// </summary>
        public string EntrySearch = string.Empty;
    }

    /// <summary>
    /// v2 的「资源分组」页签；
    /// <para>继承 v1 的左右布局：左侧是分组、右侧是该分组内的资源（可拖入/重命名/多选/删除）。</para>
    /// </summary>
    public class QuarkAssetGroupTabV2
    {
        const string DATA_FILE_NAME = "QuarkAsset_V2_GroupTabData.json";

        QuarkAssetWindowV2 window;
        QuarkAssetSettingsV2 settings;
        QuarkAssetGroupTabDataV2 data;
        QuarkGroupTreeViewV2 groupTree;
        QuarkEntryTreeViewV2 entryTree;
        SearchField groupSearchField;
        SearchField entrySearchField;
        QuarkAssetGroupV2 selectedGroup;
        List<QuarkAssetGroupV2> selectedGroups = new List<QuarkAssetGroupV2>();
        List<QuarkAssetEntryV2> selectedEntries = new List<QuarkAssetEntryV2>();
        Rect position;
        bool resizingSplitter;
        bool saveQueued;
        bool dragOver;

        /// <summary>
        /// 选中分组数量
        /// </summary>
        int SelectedGroupCount
        {
            get { return groupTree == null ? 0 : groupTree.GetSelectedGroups().Count; }
        }

        /// <summary>
        /// 初始化
        /// </summary>
        /// <param name="parentWindow">父窗口</param>
        public void OnEnable(QuarkAssetWindowV2 parentWindow)
        {
            window = parentWindow;
            try
            {
                data = QuarkEditorUtility.GetData<QuarkAssetGroupTabDataV2>(DATA_FILE_NAME);
            }
            catch
            {
                data = null;
            }
            if (data == null)
            {
                data = new QuarkAssetGroupTabDataV2();
                QuarkEditorUtility.SaveData(DATA_FILE_NAME, data);
            }
            groupSearchField = new SearchField();
            entrySearchField = new SearchField();
            groupTree = new QuarkGroupTreeViewV2(new TreeViewState(), new MultiColumnHeader(QuarkAssetEditorUtilityV2.CreateGroupHeader()));
            entryTree = new QuarkEntryTreeViewV2(new TreeViewState(), new MultiColumnHeader(QuarkAssetEditorUtilityV2.CreateEntryHeader()));
            groupSearchField.downOrUpArrowKeyPressed += groupTree.SetFocusAndEnsureSelectedItem;
            entrySearchField.downOrUpArrowKeyPressed += entryTree.SetFocusAndEnsureSelectedItem;
            BindEvents();
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;
        }

        /// <summary>
        /// 释放
        /// </summary>
        public void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            SaveData();
        }

        /// <summary>
        /// 撤销/重做后刷新两个列表（例如 Remove All 被 Ctrl/Cmd+Z 恢复）
        /// </summary>
        void OnUndoRedoPerformed()
        {
            if (settings != null && settings.RemoveMissingGroups() > 0)
                QuarkAssetSettingsProviderV2.SaveDeferred(settings);
            if (entryTree != null)
                entryTree.ReloadData();
            if (groupTree != null)
                groupTree.ReloadData();
            if (window != null)
                window.Repaint();
        }

        /// <summary>
        /// 绑定配置
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        public void SetSettings(QuarkAssetSettingsV2 assetsSettings)
        {
            settings = assetsSettings;
            if (groupTree == null || entryTree == null)
                return;
            groupTree.SetSettings(settings);
            selectedGroups.Clear();
            entryTree.SetGroups(settings, selectedGroups);
            selectedGroup = null;
            selectedEntries.Clear();
            RestoreSelection();
            //首次打开（或上次选中的分组已删除）时自动选中第一个分组，避免右侧一片空白
            if (selectedGroup == null && settings != null && settings.Groups.Count > 0)
            {
                for (int i = 0; i < settings.Groups.Count; i++)
                {
                    if (settings.Groups[i] == null)
                        continue;
                    groupTree.SelectGroup(settings.Groups[i]);
                    break;
                }
            }
        }

        /// <summary>
        /// 刷新两个树
        /// </summary>
        public void Refresh()
        {
            if (groupTree == null || entryTree == null)
                return;
            //分组资产可能在窗口外被删除；刷新时先清掉失效引用
            QuarkAssetSettingsProviderV2.EnsureGroupColors(settings);
            if (settings != null && settings.RemoveMissingGroups() > 0)
                QuarkAssetSettingsProviderV2.SaveDeferred(settings);
            var keep = new List<QuarkAssetGroupV2>(selectedGroups);
            groupTree.ReloadData();
            var valid = new List<QuarkAssetGroupV2>();
            if (settings != null)
            {
                for (int i = 0; i < keep.Count; i++)
                {
                    if (keep[i] != null && settings.Groups.Contains(keep[i]))
                        valid.Add(keep[i]);
                }
                if (valid.Count == 0 && settings.Groups.Count > 0 && settings.Groups[0] != null)
                    valid.Add(settings.Groups[0]);
            }
            if (valid.Count > 0)
                groupTree.SelectGroups(valid);
            else
            {
                selectedGroups.Clear();
                selectedGroup = null;
                entryTree.SetGroups(settings, selectedGroups);
            }
            window.Repaint();
        }

        void RestoreSelection()
        {
            if (string.IsNullOrEmpty(data.SelectedGroupPath) || settings == null)
                return;
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                var group = settings.Groups[i];
                if (group == null)
                    continue;
                if (AssetDatabase.GetAssetPath(group) == data.SelectedGroupPath)
                {
                    groupTree.SelectGroup(group);
                    break;
                }
            }
        }

        void SaveData()
        {
            if (data == null)
                return;
            data.SplitterPercent = Mathf.Clamp(data.SplitterPercent, 0.15f, 0.85f);
            QuarkEditorUtility.SaveData(DATA_FILE_NAME, data);
        }

        void BindEvents()
        {
            groupTree.OnSelectionChanged += OnGroupSelectionChanged;
            groupTree.OnGroupRenamed += OnGroupRenamed;
            groupTree.OnDeleteRequested += OnDeleteGroups;
            groupTree.OnDuplicateRequested += OnDuplicateGroups;
            groupTree.OnSimplifyAddressesRequested += OnSimplifyGroupAddresses;
            groupTree.OnCreateGroupRequested += CreateGroup;
            groupTree.OnBundleModeChanged += OnBundleModeChanged;
            groupTree.OnContentSourceChanged += OnContentSourceChanged;
            groupTree.OnBundleNamingChanged += OnBundleNamingChanged;
            groupTree.OnStaticContentChanged += OnStaticContentChanged;
            groupTree.OnIncludeInBuildChanged += OnIncludeInBuildChanged;
            groupTree.OnReloadRequested += Refresh;

            entryTree.OnSelectionChanged += OnEntrySelectionChanged;
            entryTree.OnAddressChanged += OnAddressChanged;
            entryTree.OnDeleteRequested += OnDeleteEntries;
            entryTree.OnRemoveAllRequested += OnRemoveAllEntries;
            entryTree.OnSimplifyAddressesRequested += OnSimplifyAddresses;
            entryTree.OnMoveToGroupRequested += OnMoveEntriesToGroup;
            entryTree.OnLabelsChanged += OnLabelsChanged;
            entryTree.OnCreateLabelRequested += OnCreateLabelRequested;
        }

        const float TOOLBAR_HEIGHT = 22f;
        const float STATUS_HEIGHT = 22f;
        const float COLUMN_HEADER_HEIGHT = 22f;
        const float SPLITTER_WIDTH = 8f;

        /// <summary>
        /// 绘制；
        /// 这里刻意全部使用绝对布局（GUI.* / EditorGUI.*），不使用 GUILayout 布局组，
        /// 避免 Layout/Repaint 两次控件数不一致导致 "Getting control N's position ..." 异常。
        /// </summary>
        /// <param name="rect">本页签可用的窗口区域（由主窗口计算好后传入）</param>
        public void OnGUI(Rect rect)
        {
            position = rect;
            if (rect.width < 32f || rect.height < 32f)
                return;
            if (groupTree == null || entryTree == null)
                return;

            //顶部工具栏
            var toolbarRect = new Rect(rect.x, rect.y, rect.width, TOOLBAR_HEIGHT);
            DrawToolbar(toolbarRect);

            //底部状态栏
            var statusRect = new Rect(rect.x, rect.yMax - STATUS_HEIGHT, rect.width, STATUS_HEIGHT);
            DrawStatusBar(statusRect);

            if (settings == null)
            {
                var helpRect = new Rect(rect.x + 8f, toolbarRect.yMax + 8f, Mathf.Max(120f, rect.width - 16f), 44f);
                EditorGUI.HelpBox(helpRect, "尚未指定 QuarkAssetSettings。点击上方 Create 生成一份，或把已有配置拖到设置字段。", MessageType.Info);
                return;
            }

            //中间内容：左侧分组 / 分割条 / 右侧对象列表
            var contentRect = new Rect(rect.x, toolbarRect.yMax + 2f, rect.width,
                Mathf.Max(80f, statusRect.y - toolbarRect.yMax - 4f));
            var leftWidth = Mathf.Clamp((contentRect.width - SPLITTER_WIDTH) * data.SplitterPercent, 160f,
                Mathf.Max(160f, contentRect.width - 280f));
            var leftRect = new Rect(contentRect.x, contentRect.y, leftWidth, contentRect.height);
            var splitterRect = new Rect(leftRect.xMax, contentRect.y, SPLITTER_WIDTH, contentRect.height);
            var rightRect = new Rect(splitterRect.xMax, contentRect.y,
                Mathf.Max(80f, contentRect.xMax - splitterRect.xMax), contentRect.height);

            //拖放必须在 TreeView 之前处理：TreeView 在行区域会先消费 DragPerform，
            //放在它后面会导致“只有它不处理的地方才能拖入”。这里先接管并 Use()，TreeView 就收不到该事件。
            HandleDragAndDrop(rightRect);

            DrawGroupColumn(leftRect);
            DrawSplitter(splitterRect);
            DrawEntryColumn(rightRect);
            //高亮要画在树之上，否则会被树背景盖住
            DrawDropHighlight(rightRect);
        }

        void DrawGroupColumn(Rect rect)
        {
            var headerRect = new Rect(rect.x, rect.y, rect.width, COLUMN_HEADER_HEIGHT);
            DrawGroupColumnHeader(headerRect);
            var treeRect = new Rect(rect.x, headerRect.yMax, rect.width, Mathf.Max(20f, rect.height - headerRect.height));
            if (groupTree.searchString != data.GroupSearch)
                groupTree.searchString = data.GroupSearch;
            groupTree.OnGUI(treeRect);
        }

        void DrawEntryColumn(Rect rect)
        {
            var headerRect = new Rect(rect.x, rect.y, rect.width, COLUMN_HEADER_HEIGHT);
            DrawEntryColumnHeader(headerRect);
            var treeRect = new Rect(rect.x, headerRect.yMax, rect.width, Mathf.Max(20f, rect.height - headerRect.height));
            if (entryTree.searchString != data.EntrySearch)
                entryTree.searchString = data.EntrySearch;
            entryTree.OnGUI(treeRect);
        }

        /// <summary>
        /// 拖拽经过时高亮整个可放置区域，让“能拖到哪里”一目了然
        /// </summary>
        void DrawDropHighlight(Rect rect)
        {
            var evt = Event.current;
            if (evt.type == EventType.DragUpdated)
            {
                var inside = rect.Contains(evt.mousePosition);
                if (dragOver != inside)
                {
                    dragOver = inside;
                    window.Repaint();
                }
            }
            else if (evt.type == EventType.DragExited || evt.type == EventType.DragPerform)
            {
                if (dragOver)
                {
                    dragOver = false;
                    window.Repaint();
                }
            }
            if (!dragOver)
                return;
            EditorGUI.DrawRect(rect, new Color(0.24f, 0.49f, 0.90f, 0.10f));
            var border = new Rect(rect.x, rect.y, rect.width, 1f);
            EditorGUI.DrawRect(border, new Color(0.24f, 0.49f, 0.90f, 0.75f));
            border.y = rect.yMax - 1f;
            EditorGUI.DrawRect(border, new Color(0.24f, 0.49f, 0.90f, 0.75f));
        }

        void DrawToolbar(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            var buttonRect = new Rect(rect.x + 2f, rect.y + 2f, 104f, 18f);
            if (GUI.Button(buttonRect, "+ Create Group", EditorStyles.toolbarButton))
                CreateGroup();
            //分组区域只保留 Create Group；Add Selected/Save/Remove All 各自归位
            
            var infoRect = new Rect(buttonRect.xMax + 12f, rect.y + 2f,
                Mathf.Max(0f, rect.xMax - buttonRect.xMax - 16f), 18f);
            if (infoRect.width > 40f)
            {
                GUI.Label(infoRect, string.Format("Groups: {0}  |  Entries: {1}  |  Size: {2}",
                    settings == null ? 0 : settings.Groups.Count,
                    settings == null ? 0 : CountAllEntries(settings),
                    settings == null ? "0Byte" : QuarkUtility.FormatBytes(CountAllSize(settings))), EditorStyles.miniLabel);
            }
        }

        void DrawGroupColumnHeader(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            GUI.Label(new Rect(rect.x + 6f, rect.y + 2f, 52f, 18f), "Groups", EditorStyles.miniBoldLabel);
            var searchRect = new Rect(rect.x + 60f, rect.y + 2f, Mathf.Max(60f, rect.width - 64f), 18f);
            var newSearch = groupSearchField.OnToolbarGUI(searchRect, data.GroupSearch);
            if (newSearch != data.GroupSearch)
            {
                data.GroupSearch = newSearch;
                groupTree.searchString = newSearch;
            }
        }

        void DrawEntryColumnHeader(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);
            float y = rect.y + 2f;
            float x = rect.x + 4f;

            //多选分组：右侧显示并集，分组级设置不在这里改（用左侧列表头/右键批量改）
            if (selectedGroups.Count > 1)
            {
                var multiLabelWidth = Mathf.Max(60f, rect.width - 300f);
                GUI.Label(new Rect(x, y, multiLabelWidth, 18f), string.Format("{0} groups selected", selectedGroups.Count), EditorStyles.boldLabel);
                var multiSearchWidth = Mathf.Clamp(rect.width * 0.18f, 90f, 200f);
                var multiSearchRect = new Rect(rect.xMax - multiSearchWidth - 2f, y, multiSearchWidth, 18f);
                var multiRemoveRect = new Rect(multiSearchRect.x - 84f, y, 80f, 18f);
                var multiCount = 0;
                for (int i = 0; i < selectedGroups.Count; i++)
                {
                    if (selectedGroups[i] != null)
                        multiCount += selectedGroups[i].EntryCount;
                }
                using (new EditorGUI.DisabledScope(multiCount == 0))
                {
                    if (multiRemoveRect.x > x + 4f && GUI.Button(multiRemoveRect, new GUIContent("Remove All", GetUndoShortcutHint()), EditorStyles.toolbarButton))
                        OnRemoveAllEntries();
                }

                var multiSearch = entrySearchField.OnToolbarGUI(multiSearchRect, data.EntrySearch);
                if (multiSearch != data.EntrySearch)
                {
                    data.EntrySearch = multiSearch;
                    entryTree.searchString = multiSearch;
                }
                return;
            }

            //窄栏时只保留分组名与搜索框，避免控件互相压叠
            var compact = rect.width < 540f;
            if (selectedGroup == null)
            {
                GUI.Label(new Rect(x, y, Mathf.Max(60f, rect.width - (compact ? 100f : 340f)), 18f), "Select a group", EditorStyles.miniLabel);
            }
            else
            {
                var nameWidth = compact ? Mathf.Max(60f, rect.width - 110f) : Mathf.Min(180f, rect.width * 0.26f);
                QuarkAssetEditorUtilityV2.DrawGroupColorDot(new Rect(x, y + 4f, 10f, 10f), selectedGroup.GroupColor);
                x += 14f;
                nameWidth = Mathf.Max(40f, nameWidth - 14f);
                GUI.Label(new Rect(x, y, nameWidth, 18f), selectedGroup.GroupName, EditorStyles.boldLabel);
                x += nameWidth + 4f;

            }

            //右侧固定：Remove All + 搜索
            var searchWidth = Mathf.Clamp(rect.width * 0.18f, 90f, 200f);
            var searchRect = new Rect(rect.xMax - searchWidth - 2f, y, searchWidth, 18f);
            var removeRect = new Rect(searchRect.x - 84f, y, 80f, 18f);
            var selectedEntryCount = 0;
            for (int i = 0; i < selectedGroups.Count; i++)
            {
                if (selectedGroups[i] != null)
                    selectedEntryCount += selectedGroups[i].EntryCount;
            }
            using (new EditorGUI.DisabledScope(selectedEntryCount == 0))
            {
                if (removeRect.x > x + 4f && GUI.Button(removeRect, new GUIContent("Remove All", GetUndoShortcutHint()), EditorStyles.toolbarButton))
                    OnRemoveAllEntries();
            }

            var newSearch = entrySearchField.OnToolbarGUI(searchRect, data.EntrySearch);
            if (newSearch != data.EntrySearch)
            {
                data.EntrySearch = newSearch;
                entryTree.searchString = newSearch;
            }
        }

        static string GetUndoShortcutHint()
        {
            return "清空后可用 " + (Application.platform == RuntimePlatform.OSXEditor ? "Cmd+Z" : "Ctrl+Z") + " 撤销";
        }
        void DrawSplitter(Rect splitterRect)
        {
            EditorGUIUtility.AddCursorRect(splitterRect, MouseCursor.ResizeHorizontal);
            var evt = Event.current;
            if (evt.type == EventType.MouseDown && splitterRect.Contains(evt.mousePosition))
            {
                resizingSplitter = true;
                evt.Use();
            }
            if (resizingSplitter && evt.type == EventType.MouseDrag)
            {
                data.SplitterPercent = Mathf.Clamp((evt.mousePosition.x - position.x) / Mathf.Max(1f, position.width), 0.15f, 0.85f);
                window.Repaint();
                evt.Use();
            }
            if (evt.type == EventType.MouseUp && resizingSplitter)
            {
                resizingSplitter = false;
                SaveData();
                evt.Use();
            }
            //画一条可见的分割线
            var lineRect = new Rect(splitterRect.x + splitterRect.width * 0.5f, splitterRect.y, 1f, splitterRect.height);
            EditorGUI.DrawRect(lineRect, new Color(0.15f, 0.15f, 0.15f, 0.6f));
        }

        void DrawStatusBar(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);
            float y = rect.y + 2f;
            if (selectedGroups.Count > 1)
            {
                var entries = 0;
                long size = 0;
                for (int i = 0; i < selectedGroups.Count; i++)
                {
                    if (selectedGroups[i] == null)
                        continue;
                    entries += selectedGroups[i].EntryCount;
                    size += selectedGroups[i].TotalSize;
                }
                var invalidRemote = 0;
                for (int i = 0; i < selectedGroups.Count; i++)
                {
                    if (selectedGroups[i] != null && selectedGroups[i].ContentSource == QuarkContentSourceV2.Remote && settings != null && !settings.HasRemoteConfiguration)
                        invalidRemote++;
                }
                var suffix = invalidRemote > 0 ? string.Format("  |  ⚠ {0} 个 Remote 分组未配置远端", invalidRemote) : string.Empty;
                GUI.Label(new Rect(rect.x + 6f, y, Mathf.Max(40f, rect.width - 12f), 18f),
                    string.Format("Groups: {0}  |  Assets: {1}  |  Size: {2}  |  Selected: {3}{4}",
                        selectedGroups.Count, entries, QuarkUtility.FormatBytes(size), GetSelectedEntrySizeText(), suffix),
                    EditorStyles.miniLabel);
                return;
            }
            if (selectedGroup == null)
            {
                GUI.Label(new Rect(rect.x + 6f, y, Mathf.Max(40f, rect.width - 12f), 18f),
                    "拖拽 Project 窗口里的资源到右侧整个对象列表区域即可加入分组。", EditorStyles.miniLabel);
                return;
            }
            float x = rect.x + 6f;
            GUI.Label(new Rect(x, y, 200f, 18f), "Group: " + selectedGroup.GroupName, EditorStyles.miniLabel);
            x += 204f;
            GUI.Label(new Rect(x, y, 80f, 18f), "Assets: " + selectedGroup.EntryCount, EditorStyles.miniLabel);
            x += 84f;
            GUI.Label(new Rect(x, y, 120f, 18f), "Size: " + QuarkUtility.FormatBytes(selectedGroup.TotalSize), EditorStyles.miniLabel);
            x += 124f;
            if (selectedGroup.ContentSource == QuarkContentSourceV2.Remote && settings != null && !settings.HasRemoteConfiguration)
            {
                var oldColor = GUI.color;
                GUI.color = new Color(1f, 0.78f, 0.25f);
                GUI.Label(new Rect(x, y, Mathf.Max(120f, rect.xMax - x - 6f), 18f), "⚠ Remote 未配置：请在 Build 页签填写远端加载地址与产物目录", EditorStyles.miniBoldLabel);
                GUI.color = oldColor;
            }
            else
                GUI.Label(new Rect(x, y, Mathf.Max(40f, rect.xMax - x - 6f), 18f), "Selected: " + GetSelectedEntrySizeText(), EditorStyles.miniLabel);
        }
        string GetSelectedEntrySizeText()
        {
            long size = 0;
            for (int i = 0; i < selectedEntries.Count; i++)
                size += selectedEntries[i].GetFileSize();
            return string.Format("{0} / {1}", selectedEntries.Count, QuarkUtility.FormatBytes(size));
        }

        static int CountAllEntries(QuarkAssetSettingsV2 assetsSettings)
        {
            var count = 0;
            for (int i = 0; i < assetsSettings.Groups.Count; i++)
            {
                if (assetsSettings.Groups[i] != null)
                    count += assetsSettings.Groups[i].EntryCount;
            }
            return count;
        }

        static long CountAllSize(QuarkAssetSettingsV2 assetsSettings)
        {
            long size = 0;
            for (int i = 0; i < assetsSettings.Groups.Count; i++)
            {
                if (assetsSettings.Groups[i] != null)
                    size += assetsSettings.Groups[i].TotalSize;
            }
            return size;
        }

        #region 分组操作

        void CreateGroup()
        {
            if (settings == null)
                return;
            var previousCount = settings.Groups.Count;
            var group = QuarkAssetSettingsProviderV2.CreateGroup(settings, null);
            if (group == null)
                return;
            if (settings.Groups.Count == previousCount)
            {
                QuarkUtility.LogWarning("创建分组失败");
                return;
            }
            Refresh();
            groupTree.SelectGroup(group);
            Undo.RegisterCreatedObjectUndo(group, "Create Quark Group");
            window.ShowNotification(new GUIContent("已创建分组：" + group.GroupName));
        }

        void OnGroupRenamed(QuarkAssetGroupV2 group, string newName)
        {
            if (settings == null || group == null)
                return;
            newName = newName == null ? string.Empty : newName.Trim();
            if (string.IsNullOrEmpty(newName))
            {
                QuarkUtility.LogWarning("组名不能为空");
                return;
            }
            if (settings.ContainsGroupName(newName, group))
            {
                QuarkUtility.LogError("组名已存在：" + newName);
                return;
            }
            Undo.RecordObject(group, "Rename Quark Group");
            QuarkAssetSettingsProviderV2.RenameGroupAsset(group, newName);
            SaveDeferred();
            data.SelectedGroupPath = AssetDatabase.GetAssetPath(group);
            Refresh();
        }

        void OnDeleteGroups(IList<QuarkAssetGroupV2> groups)
        {
            if (settings == null || groups == null || groups.Count == 0)
                return;
            var message = groups.Count == 1
                ? string.Format("确定删除分组 {0} 及其资产文件？", groups[0].GroupName)
                : string.Format("确定删除 {0} 个分组及其资产文件？", groups.Count);
            if (!EditorUtility.DisplayDialog("QuarkAsset v2", message, "Delete", "Cancel"))
                return;
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null)
                    continue;
                Undo.RecordObject(settings, "Delete Quark Group");
                QuarkAssetSettingsProviderV2.DeleteGroup(settings, group);
            }
            data.SelectedGroupPath = string.Empty;
            Refresh();
        }

        void OnSimplifyGroupAddresses(IList<QuarkAssetGroupV2> groups)
        {
            if (groups == null || groups.Count == 0)
                return;
            var entries = new List<QuarkAssetEntryV2>();
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null)
                    continue;
                for (int j = 0; j < group.Entries.Count; j++)
                {
                    if (group.Entries[j] != null)
                        entries.Add(group.Entries[j]);
                }
            }
            if (entries.Count > 0)
                OnSimplifyAddresses(entries);
        }

        void OnDuplicateGroups(IList<QuarkAssetGroupV2> groups)
        {
            if (settings == null || groups == null || groups.Count == 0)
                return;
            for (int i = 0; i < groups.Count; i++)
            {
                var source = groups[i];
                if (source == null)
                    continue;
                var copy = QuarkAssetSettingsProviderV2.CreateGroup(settings, settings.GenerateUniqueGroupName(source.GroupName + " Copy"));
                if (copy == null)
                    continue;
                copy.BundleMode = source.BundleMode;
                copy.BundleNaming = source.BundleNaming;
                copy.ContentSource = source.ContentSource;
                copy.StaticContent = source.StaticContent;
                copy.BundleNamePrefix = source.BundleNamePrefix;
                //条目不能复制：同一个资源只能属于一个分组（否则构建会报 already in bundle）
                EditorUtility.SetDirty(copy);
            }
            SaveDeferred();
            Refresh();
            window.ShowNotification(new GUIContent("已复制分组设置（条目不复制）"));
        }

        void OnBundleModeChanged(IList<QuarkAssetGroupV2> groups, QuarkBundleModeV2 mode)
        {
            ApplyGroupChange(groups, "Change Bundle Mode", g => g.BundleMode = mode);
        }

        void OnContentSourceChanged(IList<QuarkAssetGroupV2> groups, QuarkContentSourceV2 source)
        {
            if (source == QuarkContentSourceV2.Remote && settings != null && !settings.HasRemoteConfiguration)
            {
                window.ShowNotification(new GUIContent("Remote 未配置：请先在 Build 页签填写远端加载地址与产物目录"));
                return;
            }
            ApplyGroupChange(groups, "Change Content Source", g => g.ContentSource = source);
        }

        void OnBundleNamingChanged(IList<QuarkAssetGroupV2> groups, QuarkBundleNamingV2 naming)
        {
            ApplyGroupChange(groups, "Change Bundle Naming", g => g.BundleNaming = naming);
        }

        void OnStaticContentChanged(IList<QuarkAssetGroupV2> groups, bool value)
        {
            ApplyGroupChange(groups, "Change Static Content", g => g.StaticContent = value);
        }

        void OnIncludeInBuildChanged(IList<QuarkAssetGroupV2> groups, bool value)
        {
            ApplyGroupChange(groups, "Change Include In Build", g => g.IncludeInBuild = value);
        }

        void ApplyGroupChange(IList<QuarkAssetGroupV2> groups, string undoName, Action<QuarkAssetGroupV2> action)
        {
            for (int i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group == null)
                    continue;
                Undo.RecordObject(group, undoName);
                action(group);
                EditorUtility.SetDirty(group);
            }
            SaveDeferred();
            groupTree.ReloadData();
            window.Repaint();
        }

        #endregion

        #region 条目操作

        void OnGroupSelectionChanged(IList<QuarkAssetGroupV2> groups)
        {
            selectedGroups.Clear();
            if (groups != null)
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i] != null)
                        selectedGroups.Add(groups[i]);
                }
            }
            //最后一个作为“添加/拖入”的目标分组；右侧列表显示所有选中分组的并集
            selectedGroup = selectedGroups.Count > 0 ? selectedGroups[selectedGroups.Count - 1] : null;
            entryTree.SetGroups(settings, selectedGroups);
            selectedEntries.Clear();
            data.SelectedGroupPath = selectedGroups.Count == 1 ? AssetDatabase.GetAssetPath(selectedGroup) : string.Empty;
            SaveData();
            window.Repaint();
        }

        void OnEntrySelectionChanged(List<QuarkAssetEntryV2> entries)
        {
            selectedEntries = entries ?? new List<QuarkAssetEntryV2>();
            window.Repaint();
        }

        /// <summary>
        /// 找到条目所属的分组；多选分组时右侧是并集，按条目 GUI 反查
        /// </summary>
        QuarkAssetGroupV2 FindOwner(QuarkAssetEntryV2 entry)
        {
            if (settings == null || entry == null)
                return null;
            return settings.FindGroupByGuid(entry.Guid, out var ignoredEntry);
        }
        void OnAddressChanged(QuarkAssetEntryV2 entry, string newAddress)
        {
            var owner = FindOwner(entry);
            if (entry == null || owner == null)
                return;
            newAddress = newAddress == null ? string.Empty : newAddress.Trim();
            if (string.IsNullOrEmpty(newAddress))
            {
                QuarkUtility.LogWarning("Address 不能为空");
                return;
            }
            if (IsAddressInUse(newAddress, entry))
            {
                QuarkUtility.LogError("Address 已被占用：" + newAddress);
                entryTree.ReloadData();
                return;
            }
            Undo.RecordObject(owner, "Rename Address");
            entry.Address = newAddress;
            EditorUtility.SetDirty(owner);
            SaveDeferred();
            entryTree.ReloadData();
        }

        bool IsAddressInUse(string address, QuarkAssetEntryV2 exclude)
        {
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                var group = settings.Groups[i];
                if (group == null)
                    continue;
                for (int j = 0; j < group.Entries.Count; j++)
                {
                    var other = group.Entries[j];
                    if (other == null || other == exclude)
                        continue;
                    if (string.Equals(other.Address, address, StringComparison.Ordinal))
                        return true;
                }
            }
            return false;
        }

        void OnDeleteEntries(IList<QuarkAssetEntryV2> entries)
        {
            if (entries == null || entries.Count == 0)
                return;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var owner = FindOwner(entry);
                if (entry == null || owner == null)
                    continue;
                Undo.RegisterCompleteObjectUndo(owner, "Remove Entries");
                owner.RemoveEntry(entry.Guid);
                EditorUtility.SetDirty(owner);
            }
            SaveDeferred();
            entryTree.ReloadData();
            groupTree.ReloadData();
            selectedEntries.Clear();
            window.Repaint();
        }

        void OnRemoveAllEntries()
        {
            if (selectedGroups.Count == 0)
                return;
            var total = 0;
            for (int i = 0; i < selectedGroups.Count; i++)
                total += selectedGroups[i] == null ? 0 : selectedGroups[i].EntryCount;
            if (total == 0)
                return;
            var message = selectedGroups.Count == 1
                ? string.Format("清空分组 {0} 的全部 {1} 个资源？", selectedGroups[0].GroupName, total)
                : string.Format("清空 {0} 个分组的全部 {1} 个资源？", selectedGroups.Count, total);
            if (!EditorUtility.DisplayDialog("QuarkAsset v2", message, "Clear", "Cancel"))
                return;
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Remove All Entries");
            for (int i = 0; i < selectedGroups.Count; i++)
            {
                var group = selectedGroups[i];
                if (group == null)
                    continue;
                //整对象快照，保证清空 List 后 Ctrl/Cmd+Z 能完整恢复
                Undo.RegisterCompleteObjectUndo(group, "Remove All Entries");
                group.RemoveAllEntries();
                EditorUtility.SetDirty(group);
            }
            SaveDeferred();
            entryTree.ReloadData();
            groupTree.ReloadData();
            window.Repaint();
        }

        void OnSimplifyAddresses(IList<QuarkAssetEntryV2> entries)
        {
            if (entries == null || entries.Count == 0)
                return;
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var owner = FindOwner(entry);
                if (entry == null || owner == null)
                    continue;
                var name = entry.AssetName;
                if (string.IsNullOrEmpty(name))
                    continue;
                var candidate = name;
                var index = 1;
                while (used.Contains(candidate) || IsAddressInUse(candidate, entry))
                {
                    candidate = name + "_" + index;
                    index++;
                }
                used.Add(candidate);
                Undo.RecordObject(owner, "Simplify Addresses");
                entry.Address = candidate;
                EditorUtility.SetDirty(owner);
            }
            SaveDeferred();
            entryTree.ReloadData();
        }

        void OnMoveEntriesToGroup(IList<QuarkAssetEntryV2> entries, QuarkAssetGroupV2 target)
        {
            if (target == null || entries == null || entries.Count == 0)
                return;
            var moved = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var owner = FindOwner(entry);
                if (entry == null || owner == null || owner == target || target.ContainsGuid(entry.Guid))
                    continue;
                Undo.RecordObject(owner, "Move Entries");
                Undo.RecordObject(target, "Move Entries");
                owner.RemoveEntry(entry.Guid);
                target.AddEntry(entry);
                EditorUtility.SetDirty(owner);
                EditorUtility.SetDirty(target);
                moved++;
            }
            SaveDeferred();
            entryTree.ReloadData();
            groupTree.ReloadData();
            selectedEntries.Clear();
            window.ShowNotification(new GUIContent(string.Format("已移动 {0} 个资源到 {1}", moved, target.GroupName)));
        }

        void OnLabelsChanged(IList<QuarkAssetEntryV2> entries)
        {
            MarkOwnersDirty(entries);
            SaveDeferred();
            entryTree.ReloadData();
        }

        void OnCreateLabelRequested(IList<QuarkAssetEntryV2> entries)
        {
            QuarkAssetInputPopupV2.Show("New Label", string.Empty, label =>
            {
                if (string.IsNullOrEmpty(label))
                    return;
                if (!settings.Labels.Contains(label))
                    settings.Labels.Add(label);
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry != null && !entry.Labels.Contains(label))
                        entry.Labels.Add(label);
                }
                MarkOwnersDirty(entries);
                SaveDeferred();
                entryTree.ReloadData();
            });
        }

        void MarkOwnersDirty(IList<QuarkAssetEntryV2> entries)
        {
            if (entries == null)
                return;
            for (int i = 0; i < entries.Count; i++)
            {
                var owner = FindOwner(entries[i]);
                if (owner != null)
                    EditorUtility.SetDirty(owner);
            }
        }
        /// <summary>
        /// 接管整个右侧区域的拖放；
        /// <para>必须在 TreeView.OnGUI 之前调用：TreeView 在行区域会消费 DragPerform，
        /// 放在它之后会出现“只有某些位置能拖入”的问题。</para>
        /// </summary>
        void HandleDragAndDrop(Rect dropRect)
        {
            var evt = Event.current;
            if (evt.type == EventType.DragExited)
            {
                if (dragOver)
                {
                    dragOver = false;
                    window.Repaint();
                }
                return;
            }
            var inside = dropRect.Contains(evt.mousePosition);
            if (!inside)
            {
                if (dragOver)
                {
                    dragOver = false;
                    window.Repaint();
                }
                return;
            }
            if (evt.type == EventType.DragUpdated)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (!dragOver)
                {
                    dragOver = true;
                    window.Repaint();
                }
                //吃掉事件，避免 TreeView 也去处理它
                evt.Use();
            }
            else if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                var guids = new List<string>();
                var paths = DragAndDrop.paths;
                if (paths != null)
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        var guid = AssetDatabase.AssetPathToGUID(paths[i]);
                        if (!string.IsNullOrEmpty(guid))
                            guids.Add(guid);
                    }
                }
                if (guids.Count == 0 && DragAndDrop.objectReferences != null)
                {
                    for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                    {
                        var assetPath = AssetDatabase.GetAssetPath(DragAndDrop.objectReferences[i]);
                        var guid = AssetDatabase.AssetPathToGUID(assetPath);
                        if (!string.IsNullOrEmpty(guid))
                            guids.Add(guid);
                    }
                }
                dragOver = false;
                //先吃掉事件，再执行添加（添加过程会重载树）
                evt.Use();
                QuarkUtility.LogInfo(string.Format("拖入 {0} 个资源到分组 {1}", guids.Count, selectedGroup == null ? "<new>" : selectedGroup.GroupName));
                AddGuids(guids);
                window.Repaint();
            }
        }

        void AddGuids(List<string> guids)
        {
            if (settings == null || guids == null || guids.Count == 0)
                return;
            //拖入文件夹时展开其下所有资源（只在这一刻展开，不保留“按后缀扫描”的语义）
            var expanded = ExpandFolders(guids);
            if (expanded.Count == 0)
                return;
            if (selectedGroup == null)
            {
                var group = QuarkAssetSettingsProviderV2.CreateGroup(settings, settings.GenerateUniqueGroupName("New Group"));
                if (group == null)
                    return;
                selectedGroup = group;
                groupTree.ReloadData();
                groupTree.SelectGroup(group);
            }
            Undo.RecordObject(selectedGroup, "Add Entries");
            var added = 0;
            var duplicated = 0;
            var inOtherGroup = 0;
            for (int i = 0; i < expanded.Count; i++)
            {
                var guid = expanded[i];
                if (settings.FindGroupByGuid(guid, out var existingEntry) != null)
                {
                    if (existingEntry != null && selectedGroup.ContainsGuid(guid))
                        duplicated++;
                    else
                        inOtherGroup++;
                    continue;
                }
                var assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (selectedGroup.AddEntry(guid, assetPath))
                    added++;
            }
            EditorUtility.SetDirty(selectedGroup);
            SaveDeferred();
            entryTree.SetGroup(settings, selectedGroup);
            groupTree.ReloadData();
            groupTree.SelectGroup(selectedGroup);
            var message = string.Format("已添加 {0} 个资源", added);
            if (duplicated > 0 || inOtherGroup > 0)
                message += string.Format("（重复 {0}，已在其它分组 {1}）", duplicated, inOtherGroup);
            QuarkUtility.LogInfo(message);
            window.ShowNotification(new GUIContent(message));
        }

        /// <summary>
        /// 展开文件夹（只收集当前存在的资源）
        /// </summary>
        static List<string> ExpandFolders(List<string> guids)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < guids.Count; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path))
                    continue;
                if (!AssetDatabase.IsValidFolder(path))
                {
                    if (seen.Add(guids[i]))
                        result.Add(guids[i]);
                    continue;
                }
                var files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
                for (int j = 0; j < files.Length; j++)
                {
                    var file = files[j].Replace("\\", "/");
                    if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var relative = ToProjectRelativePath(file);
                    if (string.IsNullOrEmpty(relative))
                        continue;
                    var guid = AssetDatabase.AssetPathToGUID(relative);
                    if (string.IsNullOrEmpty(guid))
                        continue;
                    if (seen.Add(guid))
                        result.Add(guid);
                }
            }
            return result;
        }

        static string ToProjectRelativePath(string absolutePath)
        {
            var root = QuarkAssetBuilderV2.GetProjectRoot().Replace("\\", "/").TrimEnd('/');
            var full = absolutePath.Replace("\\", "/");
            if (!full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                return string.Empty;
            return full.Substring(root.Length + 1);
        }

        /// <summary>
        /// 延迟保存：避免在 OnGUI/重命名回调中触发 AssetDatabase 刷新导致布局中断
        /// </summary>
        void SaveDeferred()
        {
            if (saveQueued)
                return;
            saveQueued = true;
            EditorApplication.delayCall += () =>
            {
                saveQueued = false;
                if (settings == null)
                    return;
                for (int i = 0; i < settings.Groups.Count; i++)
                {
                    if (settings.Groups[i] != null)
                        EditorUtility.SetDirty(settings.Groups[i]);
                }
                settings.SaveSettings();
            };
        }

        #endregion
    }
}
