using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 条目列表的行数据
    /// </summary>
    public class QuarkEntryTreeViewItemV2 : TreeViewItem
    {
        /// <summary>
        /// 对应的条目
        /// </summary>
        public QuarkAssetEntryV2 Entry;
        /// <summary>
        /// 条目所属的分组（多选分组时用于 Group 列）
        /// </summary>
        public QuarkAssetGroupV2 Group;

        /// <summary>
        /// 构造
        /// </summary>
        /// <param name="id">行 id</param>
        /// <param name="entry">条目</param>
        public QuarkEntryTreeViewItemV2(int id, QuarkAssetEntryV2 entry, QuarkAssetGroupV2 group)
            : base(id, 0, entry == null ? "Missing" : entry.Address)
        {
            Entry = entry;
            Group = group;
            icon = QuarkAssetEditorUtilityV2.GetEntryIcon(entry);
        }
    }

    /// <summary>
    /// v2 编辑器右侧的条目树；
    /// <para>条目由用户拖入/手动添加，只读的后缀名扫描已废弃。</para>
    /// </summary>
    public class QuarkEntryTreeViewV2 : TreeView
    {
        readonly List<QuarkAssetEntryV2> entries = new List<QuarkAssetEntryV2>();
        readonly List<QuarkAssetGroupV2> groups = new List<QuarkAssetGroupV2>();
        QuarkAssetSettingsV2 settings;
        double lastClickTime;
        int lastClickId = -1;
        int renamingItemId = -1;
        List<QuarkAssetEntryV2> selectionBeforeContext;

        /// <summary>
        /// 选中项变化
        /// </summary>
        public event Action<List<QuarkAssetEntryV2>> OnSelectionChanged;
        /// <summary>
        /// 条目 address 修改
        /// </summary>
        public event Action<QuarkAssetEntryV2, string> OnAddressChanged;
        /// <summary>
        /// 请求删除条目
        /// </summary>
        public event Action<IList<QuarkAssetEntryV2>> OnDeleteRequested;
        /// <summary>
        /// 请求移除全部
        /// </summary>
        public event Action OnRemoveAllRequested;
        /// <summary>
        /// 请求简化 address
        /// </summary>
        public event Action<IList<QuarkAssetEntryV2>> OnSimplifyAddressesRequested;
        /// <summary>
        /// 请求把条目移动到别的分组
        /// </summary>
        public event Action<IList<QuarkAssetEntryV2>, QuarkAssetGroupV2> OnMoveToGroupRequested;
        /// <summary>
        /// 标签变化
        /// </summary>
        public event Action<IList<QuarkAssetEntryV2>> OnLabelsChanged;
        /// <summary>
        /// 新建标签
        /// </summary>
        public event Action<IList<QuarkAssetEntryV2>> OnCreateLabelRequested;

        /// <summary>
        /// 构造
        /// </summary>
        /// <param name="state">状态</param>
        /// <param name="header">列头</param>
        public QuarkEntryTreeViewV2(TreeViewState state, MultiColumnHeader header)
            : base(state, header)
        {
            showAlternatingRowBackgrounds = true;
            showBorder = true;
            rowHeight = 20f;
            multiColumnHeader.sortingChanged += OnSortingChanged;
            Reload();
        }

        /// <summary>
        /// 绑定数据
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        /// <param name="assetGroup">当前分组</param>
        public void SetGroup(QuarkAssetSettingsV2 assetsSettings, QuarkAssetGroupV2 assetGroup)
        {
            SetGroups(assetsSettings, assetGroup);
        }

        /// <summary>
        /// 绑定数据（多个分组时右侧列表显示并集）
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        /// <param name="assetGroups">选中的分组</param>
        public void SetGroups(QuarkAssetSettingsV2 assetsSettings, IList<QuarkAssetGroupV2> assetGroups)
        {
            settings = assetsSettings;
            groups.Clear();
            if (assetGroups != null)
            {
                for (int i = 0; i < assetGroups.Count; i++)
                {
                    if (assetGroups[i] != null)
                        groups.Add(assetGroups[i]);
                }
            }
            Reload();
        }

        /// <summary>
        /// 绑定单个分组
        /// </summary>
        /// <param name="assetsSettings">配置</param>
        /// <param name="assetGroup">分组</param>
        public void SetGroups(QuarkAssetSettingsV2 assetsSettings, QuarkAssetGroupV2 assetGroup)
        {
            settings = assetsSettings;
            groups.Clear();
            if (assetGroup != null)
                groups.Add(assetGroup);
            Reload();
        }

        /// <summary>
        /// 当前条目数量
        /// </summary>
        public int Count
        {
            get { return entries.Count; }
        }

        /// <summary>
        /// 取当前分组
        /// </summary>
        public QuarkAssetGroupV2 Group
        {
            get { return groups.Count == 1 ? groups[0] : null; }
        }

        /// <summary>
        /// 重建
        /// </summary>
        public void ReloadData()
        {
            Reload();
        }

        /// <summary>
        /// 取选中条目
        /// </summary>
        /// <returns>条目列表</returns>
        public List<QuarkAssetEntryV2> GetSelectedEntries()
        {
            var result = new List<QuarkAssetEntryV2>();
            var selection = GetSelection();
            for (int i = 0; i < selection.Count; i++)
            {
                var index = selection[i];
                if (index >= 0 && index < entries.Count && entries[index] != null)
                    result.Add(entries[index]);
            }
            return result;
        }

        /// <summary>
        /// 触发地址重命名
        /// </summary>
        /// <param name="entry">条目</param>
        public void TriggerRename(QuarkAssetEntryV2 entry)
        {
            var index = entries.IndexOf(entry);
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
            entries.Clear();
            var root = new TreeViewItem { id = -1, depth = -1, displayName = "Root" };
            var allItems = new List<TreeViewItem>();
            for (int g = 0; g < groups.Count; g++)
            {
                var currentGroup = groups[g];
                if (currentGroup == null || currentGroup.Entries == null)
                    continue;
                for (int i = 0; i < currentGroup.Entries.Count; i++)
                {
                    var entry = currentGroup.Entries[i];
                    if (entry == null)
                        continue;
                    entries.Add(entry);
                    allItems.Add(new QuarkEntryTreeViewItemV2(entries.Count - 1, entry, currentGroup));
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
                OnSelectionChanged(GetSelectedEntries());
        }

        protected override void SingleClickedItem(int id)
        {
            base.SingleClickedItem(id);
            renamingItemId = -1;
            //慢速双击：改 address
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
            var entry = GetEntry(id);
            if (entry == null)
                return;
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(entry.AssetPath);
            if (asset != null)
            {
                EditorGUIUtility.PingObject(asset);
                Selection.activeObject = asset;
            }
        }

        protected override void KeyEvent()
        {
            var evt = Event.current;
            if (evt != null && evt.type == EventType.KeyDown && QuarkGroupTreeViewV2.IsRenameShortcut(evt))
            {
                var selection = GetSelection();
                if (selection.Count == 1)
                {
                    var item = FindItem(selection[0], rootItem) as QuarkEntryTreeViewItemV2;
                    if (item != null && item.Entry != null)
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
        protected override bool CanRename(TreeViewItem item)
        {
            var entryItem = item as QuarkEntryTreeViewItemV2;
            return entryItem != null && entryItem.Entry != null;
        }

        protected override void RenameEnded(RenameEndedArgs args)
        {
            base.RenameEnded(args);
            renamingItemId = -1;
            var item = FindItem(args.itemID, rootItem) as QuarkEntryTreeViewItemV2;
            if (item == null || item.Entry == null)
                return;
            if (!args.acceptedRename || string.IsNullOrEmpty(args.newName))
            {
                Reload();
                return;
            }
            if (OnAddressChanged != null)
                OnAddressChanged(item.Entry, args.newName);
            Reload();
        }

        protected override Rect GetRenameRect(Rect rowRect, int row, TreeViewItem item)
        {
            //Address 在第 2 列（第 1 列是 Group），输入框只覆盖 Address 文本区域
            var groupWidth = multiColumnHeader != null ? multiColumnHeader.GetColumnRect(0).width : 0f;
            var addressWidth = multiColumnHeader != null ? multiColumnHeader.GetColumnRect(1).width : rowRect.width;
            return new Rect(rowRect.x + groupWidth + rowRect.height + 2f, rowRect.y,
                Mathf.Max(40f, addressWidth - rowRect.height - 4f), rowRect.height);
        }

        protected override void ContextClicked()
        {
            var selected = GetSelectedEntries();
            if (selected.Count == 0 && selectionBeforeContext != null && selectionBeforeContext.Count > 0)
                selected = selectionBeforeContext;
            if (selected.Count > 0)
            {
                var first = entries.IndexOf(selected[0]);
                if (first >= 0)
                {
                    ContextClickedItem(first);
                    return;
                }
            }
            //没有选中项时，对象区空白右键不提供操作：
            //“Add Selected”在左上角工具条已经有，重复放这里没有意义
            base.ContextClicked();
        }
        protected override void ContextClickedItem(int id)
        {
            base.ContextClickedItem(id);
            var selected = GetSelectedEntries();
            //右键未选中的行时，先把该行变成当前选择
            var clickedEntry = GetEntry(id);
            if (selectionBeforeContext != null && selectionBeforeContext.Count > 1 && clickedEntry != null && selectionBeforeContext.Contains(clickedEntry))
            {
                selected = new List<QuarkAssetEntryV2>(selectionBeforeContext);
                var ids = new List<int>();
                for (int i = 0; i < selected.Count; i++)
                {
                    var index = entries.IndexOf(selected[i]);
                    if (index >= 0)
                        ids.Add(index);
                }
                if (ids.Count > 0)
                    SetSelection(ids, TreeViewSelectionOptions.FireSelectionChanged);
            }
            else if (clickedEntry != null && !selected.Contains(clickedEntry))
            {
                SetSelection(new List<int> { id }, TreeViewSelectionOptions.FireSelectionChanged);
                selected = new List<QuarkAssetEntryV2> { clickedEntry };
            }
            selectionBeforeContext = null;
            if (selected.Count == 0)
                return;
            var menu = new GenericMenu();
            if (selected.Count == 1)
            {
                var entry = selected[0];
                menu.AddItem(new GUIContent("Rename Address\t" + (Application.platform == RuntimePlatform.OSXEditor ? "Cmd+Enter" : "F2")), false, () => TriggerRename(entry));
                menu.AddItem(new GUIContent("Ping Asset"), false, () =>
                {
                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(entry.AssetPath);
                    if (asset != null)
                    {
                        EditorGUIUtility.PingObject(asset);
                        Selection.activeObject = asset;
                    }
                });
                menu.AddSeparator(string.Empty);
                menu.AddItem(new GUIContent("Copy Asset Path"), false, () => EditorGUIUtility.systemCopyBuffer = entry.AssetPath);
                menu.AddItem(new GUIContent("Copy GUID"), false, () => EditorGUIUtility.systemCopyBuffer = entry.Guid);
                menu.AddSeparator(string.Empty);
            }
            //V1/V2 常用条目操作：移动、删除、简化、复制
            AddMoveToGroupMenu(menu, selected);
            menu.AddItem(new GUIContent(selected.Count > 1 ? "Delete Selected (" + selected.Count + ")" : "Delete"), false, () =>
            {
                if (OnDeleteRequested != null)
                    OnDeleteRequested(selected);
            });
            menu.AddItem(new GUIContent(selected.Count > 1 ? "Simplify Addresses" : "Simplify Address"), false, () =>
            {
                if (OnSimplifyAddressesRequested != null)
                    OnSimplifyAddressesRequested(selected);
            });
            if (selected.Count == 1)
                menu.AddItem(new GUIContent("Copy Address"), false, () => EditorGUIUtility.systemCopyBuffer = selected[0].Address);
            else
                menu.AddItem(new GUIContent("Copy " + selected.Count + " Addresses"), false,
                    () => EditorGUIUtility.systemCopyBuffer = string.Join("\n", selected.ConvertAll(x => x.Address).ToArray()));
            menu.AddSeparator(string.Empty);
            AddLabelMenu(menu, selected);
            menu.ShowAsContext();
        }
        void AddLabelMenu(GenericMenu menu, List<QuarkAssetEntryV2> selected)
        {
            //可添加的标签：配置里的标签表
            if (settings != null)
            {
                for (int i = 0; i < settings.Labels.Count; i++)
                {
                    var label = settings.Labels[i];
                    if (string.IsNullOrEmpty(label))
                        continue;
                    var value = label;
                    var allHave = selected.TrueForAll(e => e.Labels.Contains(value));
                    menu.AddItem(new GUIContent("Labels/" + (allHave ? "Remove " : "Add ") + value), allHave, () =>
                    {
                        for (int j = 0; j < selected.Count; j++)
                        {
                            var labels = selected[j].Labels;
                            if (allHave)
                                labels.Remove(value);
                            else if (!labels.Contains(value))
                                labels.Add(value);
                        }
                        if (OnLabelsChanged != null)
                            OnLabelsChanged(selected);
                    });
                }
            }
            menu.AddItem(new GUIContent("Labels/New Label..."), false, () =>
            {
                if (OnCreateLabelRequested != null)
                    OnCreateLabelRequested(selected);
            });
            //移除条目身上已有的标签
            var existing = new List<string>();
            for (int i = 0; i < selected.Count; i++)
            {
                var labels = selected[i].Labels;
                for (int j = 0; j < labels.Count; j++)
                {
                    if (!existing.Contains(labels[j]))
                        existing.Add(labels[j]);
                }
            }
            for (int i = 0; i < existing.Count; i++)
            {
                var label = existing[i];
                menu.AddItem(new GUIContent("Labels/Remove From Entry/" + label), false, () =>
                {
                    for (int j = 0; j < selected.Count; j++)
                        selected[j].Labels.Remove(label);
                    if (OnLabelsChanged != null)
                        OnLabelsChanged(selected);
                });
            }
        }

        void AddMoveToGroupMenu(GenericMenu menu, List<QuarkAssetEntryV2> selected)
        {
            if (settings == null)
                return;
            var owners = new HashSet<QuarkAssetGroupV2>();
            for (int i = 0; i < selected.Count; i++)
            {
                var owner = settings.FindGroupByGuid(selected[i].Guid, out var _);
                if (owner != null)
                    owners.Add(owner);
            }
            for (int i = 0; i < settings.Groups.Count; i++)
            {
                var target = settings.Groups[i];
                if (target == null || (owners.Count == 1 && owners.Contains(target)))
                    continue;
                var value = target;
                menu.AddItem(new GUIContent("Move To Group/" + target.GroupName), false, () =>
                {
                    if (OnMoveToGroupRequested != null)
                        OnMoveToGroupRequested(selected, value);
                });
            }
        }

        QuarkAssetEntryV2 GetEntry(int id)
        {
            if (id < 0 || id >= entries.Count)
                return null;
            return entries[id];
        }

        void OnSortingChanged(MultiColumnHeader header)
        {
            var single = Group;
            if (single == null)
                return;
            var sortedColumns = header.state.sortedColumns;
            if (sortedColumns.Length == 0)
                return;
            var column = sortedColumns[0];
            var ascending = header.IsSortedAscending(column);
            var list = single.Entries;
            switch (column)
            {
                case 0:
                    list.Sort((lhs, rhs) => Compare(ascending, lhs.Address, rhs.Address));
                    break;
                case 1:
                    list.Sort((lhs, rhs) =>
                    {
                        var lt = lhs.AssetType == null ? string.Empty : lhs.AssetType.Name;
                        var rt = rhs.AssetType == null ? string.Empty : rhs.AssetType.Name;
                        return Compare(ascending, lt, rt);
                    });
                    break;
                case 2:
                    list.Sort((lhs, rhs) => ascending ? lhs.GetFileSize().CompareTo(rhs.GetFileSize()) : rhs.GetFileSize().CompareTo(lhs.GetFileSize()));
                    break;
                case 3:
                    list.Sort((lhs, rhs) => Compare(ascending, string.Join(",", lhs.Labels.ToArray()), string.Join(",", rhs.Labels.ToArray())));
                    break;
                case 4:
                    list.Sort((lhs, rhs) => Compare(ascending, lhs.AssetPath, rhs.AssetPath));
                    break;
            }
            EditorUtility.SetDirty(single);
            Reload();
        }

        static int Compare(bool ascending, string lhs, string rhs)
        {
            var result = string.Compare(lhs, rhs, StringComparison.OrdinalIgnoreCase);
            return ascending ? result : -result;
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            var item = args.item as QuarkEntryTreeViewItemV2;
            if (item == null || item.Entry == null)
            {
                base.RowGUI(args);
                return;
            }
            var entry = item.Entry;
            for (int i = 0; i < args.GetNumVisibleColumns(); i++)
            {
                var cellRect = args.GetCellRect(i);
                var column = args.GetColumn(i);
                switch (column)
                {
                    case 0:
                        {
                            var dotRect = new Rect(cellRect.x + 3f, cellRect.y + Mathf.Max(0f, (cellRect.height - 9f) * 0.5f), 9f, 9f);
                            QuarkAssetEditorUtilityV2.DrawGroupColorDot(dotRect, item.Group == null ? Color.gray : item.Group.GroupColor);
                            var labelRect = new Rect(cellRect.x + 16f, cellRect.y, Mathf.Max(10f, cellRect.width - 18f), cellRect.height);
                            DefaultGUI.Label(labelRect, item.Group == null ? string.Empty : item.Group.GroupName, args.selected, args.focused);
                        }
                        break;
                    case 1:
                        {
                            var iconRect = new Rect(cellRect.x + 2, cellRect.y, cellRect.height, cellRect.height);
                            GUI.DrawTexture(iconRect, item.icon, ScaleMode.ScaleToFit);
                            var labelRect = new Rect(cellRect.x + cellRect.height + 2, cellRect.y, Mathf.Max(10f, cellRect.width - cellRect.height - 4), cellRect.height);
                            if (item.id != renamingItemId)
                                DefaultGUI.Label(labelRect, entry.Address, args.selected, args.focused);
                        }
                        break;
                    case 2:
                        {
                            var type = entry.AssetType;
                            DefaultGUI.Label(cellRect, type == null ? "<missing>" : type.Name, args.selected, args.focused);
                        }
                        break;
                    case 3:
                        DefaultGUI.Label(cellRect, QuarkUtility.FormatBytes(entry.GetFileSize()), args.selected, args.focused);
                        break;
                    case 4:
                        {
                            var labels = entry.Labels;
                            var text = labels.Count == 0 ? string.Empty : string.Join(",", labels.ToArray());
                            DefaultGUI.Label(cellRect, text, args.selected, args.focused);
                        }
                        break;
                    case 5:
                        DefaultGUI.Label(cellRect, entry.AssetPath, args.selected, args.focused);
                        break;
                }
            }
        }
    }
}
