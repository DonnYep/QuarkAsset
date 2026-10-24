using System;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 分组标识色：固定调色板 + 稳定分配；
    /// 颜色只用于编辑器里区分分组，不参与构建/运行时。
    /// </summary>
    public static class QuarkGroupColorV2
    {
        static readonly Color[] palette =
        {
            new Color32(224, 90, 90, 255),    // red
            new Color32(224, 152, 62, 255),   // orange
            new Color32(214, 196, 62, 255),   // yellow
            new Color32(124, 190, 74, 255),   // green
            new Color32(62, 190, 154, 255),   // teal
            new Color32(62, 150, 214, 255),   // blue
            new Color32(104, 118, 224, 255),  // indigo
            new Color32(154, 90, 224, 255),   // purple
            new Color32(224, 90, 192, 255),   // pink
            new Color32(150, 118, 92, 255),   // brown
            new Color32(98, 142, 142, 255),   // slate
            new Color32(170, 170, 170, 255)   // gray
        };

        /// <summary>调色板</summary>
        public static Color[] Palette
        {
            get { return palette; }
        }

        /// <summary>
        /// 按索引取调色板颜色
        /// </summary>
        public static Color FromIndex(int index)
        {
            var i = Mathf.Abs(index) % palette.Length;
            return palette[i];
        }

        /// <summary>
        /// 随机取一个调色板颜色
        /// </summary>
        public static Color RandomColor()
        {
            return palette[UnityEngine.Random.Range(0, palette.Length)];
        }

        /// <summary>
        /// 由 GUID 生成稳定颜色（旧分组升级时使用，保证多次打开颜色一致）
        /// </summary>
        public static Color FromGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return RandomColor();
            unchecked
            {
                var hash = 17;
                for (int i = 0; i < guid.Length; i++)
                    hash = hash * 31 + guid[i];
                return FromIndex(hash);
            }
        }

        /// <summary>
        /// 取一个还没被其它分组占用的颜色；调色板用尽则随机
        /// </summary>
        public static Color NextUnused(QuarkAssetSettingsV2 settings)
        {
            var used = new bool[palette.Length];
            if (settings != null)
            {
                for (int i = 0; i < settings.Groups.Count; i++)
                {
                    var group = settings.Groups[i];
                    if (group == null || !group.HasGroupColor)
                        continue;
                    for (int j = 0; j < palette.Length; j++)
                    {
                        if (IsSame(group.GroupColor, palette[j]))
                        {
                            used[j] = true;
                            break;
                        }
                    }
                }
            }
            for (int i = 0; i < used.Length; i++)
            {
                if (!used[i])
                    return palette[i];
            }
            return RandomColor();
        }

        /// <summary>
        /// 颜色是否近似相同
        /// </summary>
        public static bool IsSame(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.03f;
        }
    }
}