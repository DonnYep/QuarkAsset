using System;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 简易文本输入弹窗（用于新建分组/标签命名）；
    /// Unity 2019 没有内置的输入对话框，这里用 ShowUtility 的 EditorWindow 实现。
    /// </summary>
    public class QuarkAssetInputPopupV2 : EditorWindow
    {
        string value = string.Empty;
        Action<string> onConfirm;
        bool focusPending = true;

        /// <summary>
        /// 打开弹窗
        /// </summary>
        /// <param name="title">窗口标题</param>
        /// <param name="initialValue">初始内容</param>
        /// <param name="confirm">确认回调（取消时不调用）</param>
        public static void Show(string title, string initialValue, Action<string> confirm)
        {
            var window = CreateInstance<QuarkAssetInputPopupV2>();
            window.titleContent = new GUIContent(title);
            window.value = initialValue ?? string.Empty;
            window.onConfirm = confirm;
            window.minSize = new Vector2(280f, 74f);
            window.maxSize = new Vector2(640f, 74f);
            //Unity 2019 没有 GetMainWindowPosition，用当前焦点窗口居中
            var anchor = focusedWindow != null ? focusedWindow.position : new Rect(0f, 0f, 960f, 540f);
            window.position = new Rect(anchor.center.x - 160f, anchor.center.y - 37f, 320f, 74f);
            window.ShowUtility();
        }

        void OnGUI()
        {
            EditorGUILayout.Space(6f);
            GUI.SetNextControlName("QuarkAssetInputField");
            value = EditorGUILayout.TextField("Name", value);
            if (focusPending)
            {
                focusPending = false;
                EditorGUI.FocusTextInControl("QuarkAssetInputField");
            }
            EditorGUILayout.Space(4f);
            var evt = Event.current;
            if (evt.type == EventType.KeyDown && (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
            {
                Confirm();
                evt.Use();
                return;
            }
            if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
            {
                Close();
                evt.Use();
                return;
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", GUILayout.Width(72f)))
                Close();
            if (GUILayout.Button("OK", GUILayout.Width(72f)))
                Confirm();
            EditorGUILayout.EndHorizontal();
        }

        void Confirm()
        {
            var callback = onConfirm;
            onConfirm = null;
            var confirmValue = value == null ? string.Empty : value.Trim();
            Close();
            if (callback != null)
                callback(confirmValue);
        }
    }
}
