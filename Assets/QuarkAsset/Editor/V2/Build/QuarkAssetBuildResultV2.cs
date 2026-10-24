using System;
using System.Collections.Generic;
using Quark.Asset;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 构建期的一个包体单元（组内按打包模式切分后的结果）
    /// </summary>
    public class QuarkAssetBundleUnitV2
    {
        /// <summary>
        /// 所属分组（仅用于编辑器展示；构建过程中可能因 AssetDatabase 刷新而失效）
        /// </summary>
        public QuarkAssetGroupV2 Group;
        /// <summary>
        /// 所属分组名（构建前捕获的纯数据）
        /// </summary>
        public string GroupName;
        /// <summary>
        /// 发布位置（构建前捕获的纯数据）
        /// </summary>
        public QuarkContentSourceV2 ContentSource;
        /// <summary>
        /// 包体命名方式（构建前捕获的纯数据）
        /// </summary>
        public QuarkBundleNamingV2 BundleNaming;
        /// <summary>
        /// 构建时使用的内部包名（不含扩展名）
        /// </summary>
        public string ProvisionalName;
        /// <summary>
        /// 发布后的文件名（catalog 的 BundleKey）
        /// </summary>
        public string FinalKey;
        /// <summary>
        /// 包体内的资源
        /// </summary>
        public List<QuarkAssetEntryV2> Entries = new List<QuarkAssetEntryV2>();
        /// <summary>
        /// 是否只包含场景
        /// </summary>
        public bool IsSceneBundle;
        /// <summary>
        /// Unity 计算的包体哈希
        /// </summary>
        public string BundleHash;
        /// <summary>
        /// 包体文件大小
        /// </summary>
        public long Size;
        /// <summary>
        /// 包体文件的 MD5（v2 校验用）
        /// </summary>
        public string FileHash;
        /// <summary>
        /// 依赖的包体（内部包名）
        /// </summary>
        public List<string> Dependencies = new List<string>();
    }

    /// <summary>
    /// v2 构建结果
    /// </summary>
    public class QuarkAssetBuildResultV2
    {
        /// <summary>
        /// 是否成功
        /// </summary>
        public bool Success;
        /// <summary>
        /// 错误总览
        /// </summary>
        public string Error;
        /// <summary>
        /// 错误列表
        /// </summary>
        public List<string> Errors = new List<string>();
        /// <summary>
        /// 告警列表
        /// </summary>
        public List<string> Warnings = new List<string>();
        /// <summary>
        /// 本次构建的清单
        /// </summary>
        public QuarkManifest Manifest;
        /// <summary>
        /// 构建出的包体
        /// </summary>
        public List<QuarkAssetBundleUnitV2> Bundles = new List<QuarkAssetBundleUnitV2>();
        /// <summary>
        /// 随包资源输出目录（绝对路径）
        /// </summary>
        public string LocalOutputPath;
        /// <summary>
        /// 远端产物输出目录（绝对路径）
        /// </summary>
        public string RemoteOutputPath;
        /// <summary>
        /// 中间产物目录（绝对路径）
        /// </summary>
        public string StagingPath;
        /// <summary>
        /// 构建版本号
        /// </summary>
        public string BuildVersion;
        /// <summary>
        /// 内部构建号
        /// </summary>
        public int InternalBuildVersion;
        /// <summary>
        /// 构建时间
        /// </summary>
        public string BuildTime;
        /// <summary>
        /// 总大小
        /// </summary>
        public long TotalSize;
        /// <summary>
        /// 构建耗时（秒）
        /// </summary>
        public double ElapsedSeconds;

        /// <summary>
        /// 生成可读摘要
        /// </summary>
        public string GetSummary()
        {
            if (!Success)
                return "构建失败：" + Error;
            return string.Format("构建成功：{0}({1}) {2} 个包体 / {3}，耗时 {4:0.0}s",
                BuildVersion, InternalBuildVersion, Bundles.Count,
                QuarkUtility.FormatBytes(TotalSize), ElapsedSeconds);
        }
    }

    /// <summary>
    /// 构建报告（落盘到 QuarkAssetData/BuildReports 下，便于 CI 与排查）
    /// </summary>
    [Serializable]
    public class QuarkAssetBuildReportV2
    {
        /// <summary>
        /// 构建版本号
        /// </summary>
        public string BuildVersion;
        /// <summary>
        /// 内部构建号
        /// </summary>
        public int InternalBuildVersion;
        /// <summary>
        /// 构建时间
        /// </summary>
        public string BuildTime;
        /// <summary>
        /// 目标平台
        /// </summary>
        public string BuildTarget;
        /// <summary>
        /// 是否成功
        /// </summary>
        public bool Success;
        /// <summary>
        /// 错误信息
        /// </summary>
        public string Error;
        /// <summary>
        /// 随包输出目录
        /// </summary>
        public string LocalOutputPath;
        /// <summary>
        /// 远端输出目录
        /// </summary>
        public string RemoteOutputPath;
        /// <summary>
        /// 包体总大小
        /// </summary>
        public long TotalSize;
        /// <summary>
        /// 构建耗时
        /// </summary>
        public double ElapsedSeconds;
        /// <summary>
        /// 清单哈希
        /// </summary>
        public string ManifestHash;
        /// <summary>
        /// 包体明细
        /// </summary>
        public List<QuarkAssetBuildReportBundleV2> Bundles = new List<QuarkAssetBuildReportBundleV2>();
        /// <summary>
        /// 告警
        /// </summary>
        public List<string> Warnings = new List<string>();

        /// <summary>
        /// 由构建结果生成报告
        /// </summary>
        /// <param name="result">构建结果</param>
        /// <param name="target">目标平台</param>
        /// <param name="manifestHash">清单哈希</param>
        /// <returns>报告</returns>
        public static QuarkAssetBuildReportV2 Create(QuarkAssetBuildResultV2 result, string target, string manifestHash)
        {
            var report = new QuarkAssetBuildReportV2
            {
                BuildVersion = result.BuildVersion,
                InternalBuildVersion = result.InternalBuildVersion,
                BuildTime = result.BuildTime,
                BuildTarget = target,
                Success = result.Success,
                Error = result.Error,
                LocalOutputPath = result.LocalOutputPath,
                RemoteOutputPath = result.RemoteOutputPath,
                TotalSize = result.TotalSize,
                ElapsedSeconds = result.ElapsedSeconds,
                ManifestHash = manifestHash
            };
            report.Warnings.AddRange(result.Warnings);
            for (int i = 0; i < result.Bundles.Count; i++)
            {
                var bundle = result.Bundles[i];
                report.Bundles.Add(new QuarkAssetBuildReportBundleV2
                {
                    Key = bundle.FinalKey,
                    Group = bundle.GroupName,
                    Size = bundle.Size,
                    Hash = bundle.FileHash,
                    AssetCount = bundle.Entries.Count,
                    Remote = bundle.ContentSource == QuarkContentSourceV2.Remote,
                    Dependencies = new List<string>(bundle.Dependencies)
                });
            }
            return report;
        }
    }

    /// <summary>
    /// 构建报告中的包体条目
    /// </summary>
    [Serializable]
    public class QuarkAssetBuildReportBundleV2
    {
        /// <summary>
        /// 包体键名
        /// </summary>
        public string Key;
        /// <summary>
        /// 所属分组
        /// </summary>
        public string Group;
        /// <summary>
        /// 字节数
        /// </summary>
        public long Size;
        /// <summary>
        /// MD5
        /// </summary>
        public string Hash;
        /// <summary>
        /// 资源数量
        /// </summary>
        public int AssetCount;
        /// <summary>
        /// 是否远端
        /// </summary>
        public bool Remote;
        /// <summary>
        /// 依赖
        /// </summary>
        public List<string> Dependencies = new List<string>();
    }
}
