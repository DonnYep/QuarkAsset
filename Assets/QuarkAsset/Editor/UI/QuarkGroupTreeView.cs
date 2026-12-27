using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Quark.Editor
{
    /// <summary>
    /// 分组列表的行数据
    /// </summary>
    public class QuarkGroupTreeViewItem : TreeViewItem
    {
        /// <summary>
        /// 对应的分组
        /// </summary>
        public QuarkAssetGroup Group;

        /// <summary>
        /// 构造
        /// </summary>
        /// <param name="id">行 id</param>
        /// <param name="group">分组</param>
        public QuarkGroupTreeViewItem(int id, QuarkAssetGroup group)
            : base(id, 0, group == null ? "Missing Group" : group.GroupName)
        {
            Group = group;
            icon = QuarkAssetEditorUtility.GetGroupIcon(group);
        }
    }

    /// <summary>
    ///  编辑器左侧的分组树；
    /// <para>分组由用户手动创建，不接收文件夹拖入。</para>
    /// </summary>
    public class QuarkGroupTreeView : TreeView
    {
        readonly List<QuarkAssetGroup> groups = new List<QuarkAssetGroup>();
        QuarkAssetSettings settings;
        double lastClickTime;
        int lastClickId = -1;
        Rect renameRect;
        int renamingItemId = -1;
        List<QuarkAssetGroup> selectionBeforeContext;

        /// <summary>
        /// 选中的分组变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>> OnSelectionChanged;
        /// <summary>
        /// 分组重命名
        /// </summary>
        public event Action<QuarkAssetGroup, string> OnGroupRenamed;
        /// <summary>
        /// 请求删除分组
        /// </summary>
        public event Action<IList<QuarkAssetGroup>> OnDeleteRequested;
        /// <summary>
        /// 请求复制分组
        /// </summary>
        public event Action<IList<QuarkAssetGroup>> OnDuplicateRequested;
        /// <summary>
        /// 请求简化选中的分组内全部条目的 Address
        /// </summary>
        public event Action<IList<QuarkAssetGroup>> OnSimplifyAddressesRequested;
        /// <summary>
        /// 请求创建分组
        /// </summary>
        public event Action OnCreateGroupRequested;
        /// <summary>
        /// 打包方式变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>, QuarkBundleMode> OnBundleModeChanged;
        /// <summary>
        /// 发布位置变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>, QuarkContentSource> OnContentSourceChanged;
        /// <summary>
        /// 包体命名方式变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>, QuarkBundleNaming> OnBundleNamingChanged;
        /// <summary>
        /// 静态标记变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>, bool> OnStaticContentChanged;
        /// <summary>
        /// 参与构建标记变化
        /// </summary>
        public event Action<IList<QuarkAssetGroup>, bool> OnIncludeInBuildChanged;
        /// <summary>
        /// 分组列表需要重建（数据被外部修改）
        /// </summary>
        public event Action OnReloadRequested;

        /// <summary>
        /// 构造
        /// </summary>
        /// <param name="state">状态</param>
        /// <param name="header">列头</param>
        public QuarkGroupTreeView(TreeViewState state, MultiColumnHeader header)
            : base(state, header)
        {
            showAlternatingRowBackgrounds = true;
            showBorder = true;
            rowHeight = 20f;
            Reload();
        }

        /// <summary>
        /// 绑定配置
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        public void SetSettings(QuarkAssetSettings assetsSettings)
        {
            settings = assetsSettings;
            Reload();
        }

        /// <summary>
        /// 当前分组数量
        /// </summary>
        public int Count
        {
            get { return groups.Count; }
        }

        /// <summary>
        /// 取所有分组
        /// </summary>
        public List<QuarkAssetGroup> GetGroups()
        {
            return groups;
        }

        /// <summary>
        /// 重建
        /// </summary>
        public void ReloadData()
        {
            Reload();
        }

        /// <summary>
        /// 选中指定分组
        /// </summary>
        /// <param name="group">分组</param>
        public void SelectGroup(QuarkAssetGroup group)
        {
            var index = groups.IndexOf(group);
            if (index < 0)
                return;
            SetSelection(new List<int> { index }, TreeViewSelectionOptions.FireSelectionChanged);
        }

        /// <summary>
        /// 取当前选中的分组
        /// </summary>
        /// <returns>分组列表</returns>
        public List<QuarkAssetGroup> GetSelectedGroups()
        {
            var result = new List<QuarkAssetGroup>();
            var selection = GetSelection();
            for (int i = 0; i < selection.Count; i++)
            {
                var index = selection[i];
                if (index >= 0 && index < groups.Count && groups[index] != null)
                    result.Add(groups[index]);
            }
            return result;
        }

        /// <summary>
        /// 触发一次重命名
        /// </summary>
        /// <param name="group">目标分组</param>
        public void TriggerRename(QuarkAssetGroup group)
        {
            var index = groups.IndexOf(group);
            if (index < 0)
                return;
            var item = FindItem(index, rootItem);
            if (item != null)
            {
                renamingItemId = item.id;
                BeginRename(item);
            }
        }

        protected override TreeViewItem BuildRoot()
        {
            groups.Clear();
            var root = new TreeViewItem { id = -1, depth = -1, displayName = "Root" };
            var allItems = new List<TreeViewItem>();
            if (settings != null)
            {
                for (int i = 0; i < settings.Groups.Count; i++)
                {
                    var group = settings.Groups[i];
                    if (group == null)
                        continue;
                    groups.Add(group);
                    allItems.Add(new QuarkGroupTreeViewItem(groups.Count - 1, group));
                }
            }
            SetupParentsAndChildrenFromDepths(root, allItems);
            return root;
        }

        protected override void SelectionChanged(IList<int> selectedIds)
        {
            base.SelectionChanged(selectedIds);
            renamingItemId = -1;
            if (OnSelectionChanged != null)
                OnSelectionChanged(GetSelectedGroups());
        }

        void ShowBundleModeMenu(QuarkAssetGroup group, Rect rect)
        {
            var menu = new GenericMenu();
            foreach (QuarkBundleMode mode in Enum.GetValues(typeof(QuarkBundleMode)))
            {
                var value = mode;
                menu.AddItem(new GUIContent(QuarkAssetEditorUtility.GetBundleModeName(value)), group.BundleMode == value, () =>
                {
                    if (OnBundleModeChanged != null)
                        OnBundleModeChanged(GetEditTargets(group), value);
                });
            }
            menu.DropDown(rect);
        }

        void ShowContentSourceMenu(QuarkAssetGroup group, Rect rect)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Local（随包）"), group.ContentSource == QuarkContentSource.Local, () =>
            {
                if (OnContentSourceChanged != null)
                    OnContentSourceChanged(GetEditTargets(group), QuarkContentSource.Local);
            });
            menu.AddItem(new GUIContent("Remote（远端）"), group.ContentSource == QuarkContentSource.Remote, () =>
            {
                if (OnContentSourceChanged != null)
                    OnContentSourceChanged(GetEditTargets(group), QuarkContentSource.Remote);
            });
            menu.DropDown(rect);
        }
        List<QuarkAssetGroup> GetEditTargets(QuarkAssetGroup group)
        {
            var selected = GetSelectedGroups();
            if (selected.Count == 0 || !selected.Contains(group))
                selected = new List<QuarkAssetGroup> { group };
            return selected;
        }
        protected override void SingleClickedItem(int id)
        {
            base.SingleClickedItem(id);
            renamingItemId = -1;
            //点在颜色按钮或 Mode/Source/Static/In Build 列上时不要触发“慢速双击重命名”
            if (Event.current != null && multiColumnHeader != null)
            {
                var rowRect = GetRowRect(id);
                if (Event.current.mousePosition.x < rowRect.x + 20f)
                {
                    lastClickId = -1;
                    return;
                }
                var columns = multiColumnHeader.state.columns;
                var editableStart = rowRect.x;
                for (int i = 0; i < 3 && i < columns.Length; i++)
                    editableStart += columns[i].width;
                if (Event.current.mousePosition.x >= editableStart)
                {
                    lastClickId = -1;
                    return;
                }
            }
            //“慢速双击”重命名：两次点击间隔在 0.25s ~ 1.2s 之间；
            //快速双击（<0.25s）保留为默认行为（展开/选中）。
            var now = EditorApplication.timeSinceStartup;
            if (id == lastClickId && now - lastClickTime > 0.25 && now - lastClickTime < 1.2)
            {
                lastClickId = -1;
                var item = FindItem(id, rootItem);
                if (item != null)
                {
                    renamingItemId = item.id;
                    BeginRename(item);
                }
                return;
            }
            lastClickId = id;
            lastClickTime = now;
        }

        protected override void DoubleClickedItem(int id)
        {
            base.DoubleClickedItem(id);
            var item = FindItem(id, rootItem) as QuarkGroupTreeViewItem;
            if (item == null || item.Group == null)
                return;
            EditorGUIUtility.PingObject(item.Group);
            Selection.activeObject = item.Group;
        }

        protected override void KeyEvent()
        {
            var evt = Event.current;
            if (evt != null && evt.type == EventType.KeyDown && IsRenameShortcut(evt))
            {
                var selected = GetSelectedGroups();
                if (selected.Count == 1)
                {
                    var index = groups.IndexOf(selected[0]);
                    var item = index >= 0 ? FindItem(index, rootItem) : null;
                    if (item != null)
                    {
                        renamingItemId = item.id;
                        BeginRename(item);
                        evt.Use();
                        return;
                    }
                }
            }
            base.KeyEvent();
        }

        internal static bool IsRenameShortcut(Event evt)
        {
            if (evt == null)
                return false;
            if (evt.keyCode == KeyCode.F2)
                return true;
            if (Application.platform == RuntimePlatform.OSXEditor && evt.command &&
                (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                return true;
            return false;
        }
        protected override bool CanRename(TreeViewItem item)
        {
            return item is QuarkGroupTreeViewItem && ((QuarkGroupTreeViewItem)item).Group != null;
        }

        protected override void RenameEnded(RenameEndedArgs args)
        {
            base.RenameEnded(args);
            renamingItemId = -1;
            var item = FindItem(args.itemID, rootItem) as QuarkGroupTreeViewItem;
            if (item == null || item.Group == null)
                return;
            if (!args.acceptedRename || string.IsNullOrEmpty(args.newName))
            {
                Reload();
                return;
            }
            if (OnGroupRenamed != null)
                OnGroupRenamed(item.Group, args.newName);
            Reload();
        }

        protected override Rect GetRenameRect(Rect rowRect, int row, TreeViewItem item)
        {
            var columnWidth = multiColumnHeader != null ? multiColumnHeader.GetColumnRect(0).width : rowRect.width;
            //输入框从组名开始（颜色按钮+文件夹图标之后），正好盖住 RowGUI 里的原文
            renameRect = new Rect(rowRect.x + 18f + rowRect.height + 2f, rowRect.y,
                Mathf.Max(40f, columnWidth - rowRect.height - 22f), rowRect.height);
            return renameRect;
        }

        protected override void ContextClicked()
        {
            var selected = GetSelectedGroups();
            if (selected.Count == 0 && selectionBeforeContext != null && selectionBeforeContext.Count > 0)
                selected = selectionBeforeContext;
            if (selected.Count > 0)
            {
                var first = groups.IndexOf(selected[0]);
                if (first >= 0)
                {
                    ContextClickedItem(first);
                    return;
                }
            }
            base.ContextClicked();
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Create Group"), false, () =>
            {
                if (OnCreateGroupRequested != null)
                    OnCreateGroupRequested();
            });
            menu.AddItem(new GUIContent("Refresh"), false, () =>
            {
                if (OnReloadRequested != null)
                    OnReloadRequested();
            });
            menu.ShowAsContext();
        }
        protected override void ContextClickedItem(int id)
        {
            base.ContextClickedItem(id);
            var selected = GetSelectedGroups();
            //右键未选中的行时，先把该行变成当前选择
            var clickedGroup = id >= 0 && id < groups.Count ? groups[id] : null;
            if (selectionBeforeContext != null && selectionBeforeContext.Count > 1 && clickedGroup != null && selectionBeforeContext.Contains(clickedGroup))
            {
                selected = new List<QuarkAssetGroup>(selectionBeforeContext);
                var ids = new List<int>();
                for (int i = 0; i < selected.Count; i++)
                {
                    var index = groups.IndexOf(selected[i]);
                    if (index >= 0)
                        ids.Add(index);
                }
                if (ids.Count > 0)
                    SetSelection(ids, TreeViewSelectionOptions.FireSelectionChanged);
            }
            else if (clickedGroup != null && !selected.Contains(clickedGroup))
            {
                SetSelection(new List<int> { id }, TreeViewSelectionOptions.FireSelectionChanged);
                selected = new List<QuarkAssetGroup> { clickedGroup };
            }
            selectionBeforeContext = null;
            if (selected.Count == 0)
                return;
            var menu = new GenericMenu();
            if (selected.Count == 1)
            {
                menu.AddItem(new GUIContent("Rename\t" + (Application.platform == RuntimePlatform.OSXEditor ? "Cmd+Enter" : "F2")), false, () => TriggerRename(selected[0]));
                menu.AddItem(new GUIContent("Duplicate"), false, () =>
                {
                    if (OnDuplicateRequested != null)
                        OnDuplicateRequested(selected);
                });
                menu.AddSeparator(string.Empty);
                menu.AddItem(new GUIContent("Copy Group Name"), false, () => EditorGUIUtility.systemCopyBuffer = selected[0].GroupName);
                menu.AddItem(new GUIContent("Ping Group Asset"), false, () => EditorGUIUtility.PingObject(selected[0]));
                menu.AddSeparator(string.Empty);
            }
            menu.AddItem(new GUIContent("Randomize Color"), false, () =>
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    var group = selected[i];
                    if (group == null)
                        continue;
                    Undo.RecordObject(group, "Randomize Group Color");
                    group.GroupColor = QuarkGroupColor.RandomColor();
                    EditorUtility.SetDirty(group);
                }
                Reload();
            });
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Simplify Addresses"), false, () =>
            {
                if (OnSimplifyAddressesRequested != null)
                    OnSimplifyAddressesRequested(GetSelectedGroupsOrFallback(selected));
            });
            menu.AddItem(new GUIContent(selected.Count > 1 ? "Delete " + selected.Count + " Groups" : "Delete Group"), false, () =>
            {
                if (OnDeleteRequested != null)
                    OnDeleteRequested(GetSelectedGroupsOrFallback(selected));
            });
            menu.AddSeparator(string.Empty);
            foreach (QuarkBundleMode mode in Enum.GetValues(typeof(QuarkBundleMode)))
            {
                var value = mode;
                menu.AddItem(new GUIContent("Pack Mode/" + QuarkAssetEditorUtility.GetBundleModeName(value)), selected.TrueForAll(g => g.BundleMode == value), () =>
                {
                    if (OnBundleModeChanged != null)
                        OnBundleModeChanged(GetSelectedGroupsOrFallback(selected), value);
                });
            }
            foreach (QuarkBundleNaming naming in Enum.GetValues(typeof(QuarkBundleNaming)))
            {
                var value = naming;
                menu.AddItem(new GUIContent("Bundle Naming/" + QuarkAssetEditorUtility.GetBundleNamingName(value)), selected.TrueForAll(g => g.BundleNaming == value), () =>
                {
                    if (OnBundleNamingChanged != null)
                        OnBundleNamingChanged(GetSelectedGroupsOrFallback(selected), value);
                });
            }
            menu.AddItem(new GUIContent("Content Source/Local"), selected.TrueForAll(g => g.ContentSource == QuarkContentSource.Local), () =>
            {
                if (OnContentSourceChanged != null)
                    OnContentSourceChanged(GetSelectedGroupsOrFallback(selected), QuarkContentSource.Local);
            });
            menu.AddItem(new GUIContent("Content Source/Remote"), selected.TrueForAll(g => g.ContentSource == QuarkContentSource.Remote), () =>
            {
                if (OnContentSourceChanged != null)
                    OnContentSourceChanged(GetSelectedGroupsOrFallback(selected), QuarkContentSource.Remote);
            });
            var allStatic = selected.TrueForAll(g => g.StaticContent);
            menu.AddItem(new GUIContent("Static Content (Prevent Updates)"), allStatic, () =>
            {
                if (OnStaticContentChanged != null)
                    OnStaticContentChanged(GetSelectedGroupsOrFallback(selected), !allStatic);
            });
            var allIncluded = selected.TrueForAll(g => g.IncludeInBuild);
            menu.AddItem(new GUIContent("Include In Build"), allIncluded, () =>
            {
                if (OnIncludeInBuildChanged != null)
                    OnIncludeInBuildChanged(GetSelectedGroupsOrFallback(selected), !allIncluded);
            });
            menu.ShowAsContext();
        }

        List<QuarkAssetGroup> GetSelectedGroupsOrFallback(List<QuarkAssetGroup> fallback)
        {
            var current = GetSelectedGroups();
            return current.Count > 0 ? current : fallback;
        }

        /// <summary>
        /// 选中多个分组
        /// </summary>
        /// <param name="selection">分组列表</param>
        public void SelectGroups(IList<QuarkAssetGroup> selection)
        {
            var ids = new List<int>();
            if (selection != null)
            {
                for (int i = 0; i < selection.Count; i++)
                {
                    var index = groups.IndexOf(selection[i]);
                    if (index >= 0)
                        ids.Add(index);
                }
            }
            if (ids.Count == 0)
                return;
            SetSelection(ids, TreeViewSelectionOptions.FireSelectionChanged);
        }
        protected override void RowGUI(RowGUIArgs args)
        {
            var item = args.item as QuarkGroupTreeViewItem;
            if (item == null || item.Group == null)
            {
                base.RowGUI(args);
                return;
            }
            var group = item.Group;
            for (int i = 0; i < args.GetNumVisibleColumns(); i++)
            {
                var cellRect = args.GetCellRect(i);
                var column = args.GetColumn(i);
                switch (column)
                {
                    case 0:
                        {
                            var colorRect = new Rect(cellRect.x + 2f, cellRect.y + Mathf.Max(0f, (cellRect.height - 14f) * 0.5f), 14f, 14f);
                            var newColor = EditorGUI.ColorField(colorRect, GUIContent.none, group.GroupColor, false, false, false);
                            if (!QuarkGroupColor.IsSame(newColor, group.GroupColor))
                            {
                                Undo.RecordObject(group, "Change Group Color");
                                group.GroupColor = newColor;
                                EditorUtility.SetDirty(group);
                                QuarkAssetSettingsProvider.SaveDeferred(settings);
                            }
                            var iconRect = new Rect(cellRect.x + 18f, cellRect.y, cellRect.height, cellRect.height);
                            GUI.DrawTexture(iconRect, item.icon, ScaleMode.ScaleToFit);
                            var labelRect = new Rect(cellRect.x + 18f + cellRect.height + 2f, cellRect.y, cellRect.width - cellRect.height - 22f, cellRect.height);
                            if (item.id != renamingItemId)
                            {
                                var name = group.GroupName + (group.IncludeInBuild ? string.Empty : "  (excluded)");
                                DefaultGUI.Label(labelRect, name, args.selected, args.focused);
                            }
                        }
                        break;
                    case 1:
                        DefaultGUI.Label(cellRect, group.EntryCount.ToString(), args.selected, args.focused);
                        break;
                    case 2:
                        DefaultGUI.Label(cellRect, QuarkUtility.FormatBytes(group.TotalSize), args.selected, args.focused);
                        break;
                    case 3:
                        {
                            var modeRect = new Rect(cellRect.x + 2f, cellRect.y + 1f, cellRect.width - 4f, cellRect.height - 2f);
                            if (GUI.Button(modeRect, QuarkAssetEditorUtility.GetBundleModeShortName(group.BundleMode), EditorStyles.miniButton))
                                ShowBundleModeMenu(group, modeRect);
                        }
                        break;
                    case 4:
                        {
                            var sourceRect = new Rect(cellRect.x + 2f, cellRect.y + 1f, cellRect.width - 4f, cellRect.height - 2f);
                            if (GUI.Button(sourceRect, group.ContentSource == QuarkContentSource.Remote ? "Remote" : "Local", EditorStyles.miniButton))
                                ShowContentSourceMenu(group, sourceRect);
                        }
                        break;
                    case 5:
                        {
                            var staticContent = GUI.Toggle(new Rect(cellRect.x + 2f, cellRect.y + 2f, cellRect.width - 4f, cellRect.height - 4f), group.StaticContent, GUIContent.none);
                            if (staticContent != group.StaticContent && OnStaticContentChanged != null)
                                OnStaticContentChanged(GetEditTargets(group), staticContent);
                        }
                        break;
                    case 6:
                        {
                            var included = GUI.Toggle(new Rect(cellRect.x + 2f, cellRect.y + 2f, cellRect.width - 4f, cellRect.height - 4f), group.IncludeInBuild, GUIContent.none);
                            if (included != group.IncludeInBuild && OnIncludeInBuildChanged != null)
                                OnIncludeInBuildChanged(GetEditTargets(group), included);
                        }
                        break;
                }
            }
        }
    }
}
