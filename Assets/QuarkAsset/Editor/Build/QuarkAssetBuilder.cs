using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Quark.Asset;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Quark.Editor
{
    /// <summary>
    ///  资源构建器；
    /// <para>输入：<see cref="QuarkAssetSettings"/>（分组 + 条目 + 版本/路径配置）。</para>
    /// <para>输出：AssetBundle 产物 + QuarkManifest.json + QuarkManifest.hash + 构建报告。</para>
    /// <para>与 v1 的关键差异：使用显式 <see cref="AssetBundleBuild"/>、产物哈希取构建后的文件 MD5、不写全局 assetBundleName。</para>
    /// </summary>
    public static class QuarkAssetBuilder
    {
        /// <summary>
        /// 构建报告文件名
        /// </summary>
        public const string REPORT_FILE_NAME = "QuarkBuildReport.json";

        /// <summary>
        /// 构建报告目录；
        /// 放在 Library 下，避免每次构建都在 Assets 里产生一次资源导入。
        /// </summary>
        public static string ReportFolder
        {
            get { return Path.Combine(QuarkEditorUtility.LibraryPath, "BuildReports"); }
        }

        /// <summary>
        /// 执行构建（编辑器内使用，构建结束后会把版本号/最近构建信息写回配置资产）
        /// </summary>
        /// <param name="settings"> 配置</param>
        /// <returns>构建结果</returns>
        public static QuarkAssetBuildResult Build(QuarkAssetSettings settings)
        {
            return Build(settings, true);
        }

        /// <summary>
        /// 执行构建
        /// </summary>
        /// <param name="settings"> 配置</param>
        /// <param name="persistSettings">构建结束后是否写回配置资产；CI 传 false，避免把命令行覆盖参数与内部版本号写进仓库</param>
        /// <returns>构建结果</returns>
        public static QuarkAssetBuildResult Build(QuarkAssetSettings settings, bool persistSettings)
        {
            var result = new QuarkAssetBuildResult();
            if (settings == null)
            {
                result.Error = "配置为空";
                result.Errors.Add(result.Error);
                return result;
            }
            var stopwatch = Stopwatch.StartNew();
            var errors = new List<string>();
            var warnings = new List<string>();
            try
            {
                EditorUtility.DisplayProgressBar("QuarkAsset ", "校验配置", 0.02f);
                settings.RemoveMissingGroups();
                if (!settings.ValidateForBuild(errors, warnings))
                {
                    result.Errors.AddRange(errors);
                    result.Warnings.AddRange(warnings);
                    result.Error = errors.Count > 0 ? errors[0] : "配置校验失败";
                    return result;
                }
                result.Warnings.AddRange(warnings);
                result.BuildVersion = settings.BuildVersion;
                result.InternalBuildVersion = settings.InternalBuildVersion;
                result.BuildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                //构建期间可能触发 AssetDatabase 刷新，先把标量配置拷贝出来
                var buildVersion = settings.BuildVersion;
                var internalBuildVersion = settings.InternalBuildVersion;
                var buildTargetName = settings.TargetPlatform.ToString();
                var compression = settings.Compression;
                var aesKey = settings.EncryptManifest ? settings.ManifestAesKey : string.Empty;

                AssetDatabase.SaveAssets();

                var units = BuildUnits(settings, warnings);
                if (units.Count == 0)
                {
                    result.Error = "没有可打包的资源";
                    result.Errors.Add(result.Error);
                    return result;
                }

                var projectRoot = GetProjectRoot();
                var stagingPath = Path.GetFullPath(Path.Combine(projectRoot, settings.ExpandPath(settings.StagingBuildPath)));
                var localPath = GetLocalOutputPath(settings, projectRoot);
                var remotePath = GetRemoteOutputPath(settings, projectRoot);
                result.StagingPath = stagingPath;
                result.LocalOutputPath = localPath;
                result.RemoteOutputPath = remotePath;

                EditorUtility.DisplayProgressBar("QuarkAsset ", "清理输出目录", 0.06f);
                PrepareOutputDirectory(stagingPath, settings.CleanBuild);
                PrepareOutputDirectory(localPath, settings.CleanBuild);
                if (!string.IsNullOrEmpty(remotePath))
                    PrepareOutputDirectory(remotePath, settings.CleanBuild);

                EditorUtility.DisplayProgressBar("QuarkAsset ", "构建 AssetBundle", 0.1f);
                var bundleManifest = BuildAssetBundles(settings, units, stagingPath);

                EditorUtility.DisplayProgressBar("QuarkAsset ", "整理产物", 0.55f);
                FinalizeBundles(settings, units, bundleManifest, stagingPath, localPath, remotePath, warnings);

                EditorUtility.DisplayProgressBar("QuarkAsset ", "生成清单", 0.8f);
                var manifest = CreateManifest(units, buildVersion, internalBuildVersion, buildTargetName, compression);
                var catalogHash = WriteCatalog(manifest, aesKey, localPath, remotePath);

                result.Manifest = manifest;
                result.Bundles.AddRange(units);
                result.TotalSize = manifest.GetTotalBundleSize();
                result.Success = true;

                EditorUtility.DisplayProgressBar("QuarkAsset ", "收尾", 0.95f);
                SaveReport(settings, result, catalogHash);
                UpdateSettingsAfterBuild(settings, result, persistSettings);
            }
            catch (Exception e)
            {
                result.Success = false;
                result.Error = e.Message;
                result.Errors.Add(e.ToString());
                Debug.LogException(e);
            }
            finally
            {
                stopwatch.Stop();
                result.ElapsedSeconds = stopwatch.Elapsed.TotalSeconds;
                EditorUtility.ClearProgressBar();
            }
            return result;
        }

        /// <summary>
        /// 命令行构建入口（兼容旧调用）；
        /// 新脚本请直接使用 <see cref="QuarkAssetCI.Build"/>（带参数与退出码）。
        /// </summary>
        public static void BuildByCommandLine()
        {
            QuarkAssetCI.Build();
        }

        #region 打包单元

        static List<QuarkAssetBundleUnit> BuildUnits(QuarkAssetSettings settings, List<string> warnings)
        {
            var units = new List<QuarkAssetBundleUnit>();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int g = 0; g < settings.Groups.Count; g++)
            {
                var group = settings.Groups[g];
                if (group == null || !group.IncludeInBuild)
                    continue;
                group.RemoveInvalidEntries();
                var entries = new List<QuarkAssetEntry>(group.EntryCount);
                for (int i = 0; i < group.Entries.Count; i++)
                {
                    var entry = group.Entries[i];
                    // 上一行 RemoveInvalidEntries 已清理失效资源；避免每个条目再做一次 File.Exists。
                    if (entry != null)
                        entries.Add(entry);
                }
                if (entries.Count == 0)
                {
                    warnings.Add(string.Format("分组 {0} 没有有效资源，已跳过", group.GroupName));
                    continue;
                }
                var prefix = string.IsNullOrEmpty(group.BundleNamePrefix) ? group.GroupName : group.BundleNamePrefix;
                switch (group.BundleMode)
                {
                    case QuarkBundleMode.PackSeparately:
                        {
                            for (int i = 0; i < entries.Count; i++)
                            {
                                var entry = entries[i];
                                var suffix = Sanitize(entry.AssetName);
                                if (string.IsNullOrEmpty(suffix))
                                    suffix = "asset";
                                suffix += "_" + ShortGuid(entry.Guid);
                                var unit = CreateUnit(group, prefix, suffix, new List<QuarkAssetEntry> { entry }, usedNames);
                                unit.IsSceneBundle = entry.IsScene;
                                units.Add(unit);
                            }
                        }
                        break;
                    case QuarkBundleMode.PackTogetherByLabel:
                        {
                            var buckets = new Dictionary<string, List<QuarkAssetEntry>>(StringComparer.Ordinal);
                            for (int i = 0; i < entries.Count; i++)
                            {
                                var entry = entries[i];
                                var labelKey = GetLabelKey(entry);
                                List<QuarkAssetEntry> list;
                                if (!buckets.TryGetValue(labelKey, out list))
                                {
                                    list = new List<QuarkAssetEntry>();
                                    buckets.Add(labelKey, list);
                                }
                                list.Add(entry);
                            }
                            foreach (var pair in buckets)
                            {
                                AppendTogetherUnits(units, group, prefix, pair.Value, "label_" + Sanitize(pair.Key), usedNames);
                            }
                        }
                        break;
                    default:
                        AppendTogetherUnits(units, group, prefix, entries, string.Empty, usedNames);
                        break;
                }
            }
            return units;
        }

        static void AppendTogetherUnits(List<QuarkAssetBundleUnit> units, QuarkAssetGroup group, string prefix, List<QuarkAssetEntry> entries, string outerSuffix, HashSet<string> usedNames)
        {
            var assets = new List<QuarkAssetEntry>();
            var scenes = new List<QuarkAssetEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].IsScene)
                    scenes.Add(entries[i]);
                else
                    assets.Add(entries[i]);
            }
            if (assets.Count > 0)
            {
                var suffix = string.IsNullOrEmpty(outerSuffix) ? "assets" : outerSuffix + "_assets";
                units.Add(CreateUnit(group, prefix, suffix, assets, usedNames));
            }
            if (scenes.Count > 0)
            {
                var suffix = string.IsNullOrEmpty(outerSuffix) ? "scenes" : outerSuffix + "_scenes";
                var unit = CreateUnit(group, prefix, suffix, scenes, usedNames);
                unit.IsSceneBundle = true;
                units.Add(unit);
            }
        }

        static QuarkAssetBundleUnit CreateUnit(QuarkAssetGroup group, string prefix, string suffix, List<QuarkAssetEntry> entries, HashSet<string> usedNames)
        {
            var baseName = Sanitize(prefix) + "_" + Sanitize(suffix);
            var name = baseName;
            var index = 1;
            while (usedNames.Contains(name))
            {
                name = baseName + "_" + index;
                index++;
            }
            usedNames.Add(name);
            return new QuarkAssetBundleUnit
            {
                Group = group,
                //注意：只在这里捕获纯数据。BuildAssetBundles 可能触发 AssetDatabase 刷新，
                //之后不能再依赖 ScriptableObject 引用（实测会导致 Remote/GroupName 丢失）。
                GroupName = group == null ? string.Empty : group.GroupName,
                ContentSource = group == null ? QuarkContentSource.Local : group.ContentSource,
                BundleNaming = group == null ? QuarkBundleNaming.AppendHash : group.BundleNaming,
                ProvisionalName = name,
                FinalKey = name + ".bundle",
                Entries = entries
            };
        }

        static string GetLabelKey(QuarkAssetEntry entry)
        {
            var labels = entry.Labels;
            if (labels.Count == 0)
                return "nolabel";
            var list = new List<string>(labels.Count);
            for (int i = 0; i < labels.Count; i++)
            {
                if (!string.IsNullOrEmpty(labels[i]))
                    list.Add(labels[i].Trim());
            }
            if (list.Count == 0)
                return "nolabel";
            list.Sort(StringComparer.Ordinal);
            return string.Join("_", list.ToArray());
        }

        #endregion

        #region 构建

        static AssetBundleManifest BuildAssetBundles(QuarkAssetSettings settings, List<QuarkAssetBundleUnit> units, string stagingPath)
        {
            var builds = new AssetBundleBuild[units.Count];
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                var assetNames = new string[unit.Entries.Count];
                var addressNames = new string[unit.Entries.Count];
                for (int j = 0; j < unit.Entries.Count; j++)
                {
                    assetNames[j] = unit.Entries[j].AssetPath;
                    addressNames[j] = unit.Entries[j].Address;
                }
                builds[i] = new AssetBundleBuild
                {
                    assetBundleName = unit.ProvisionalName,
                    assetNames = assetNames,
                    addressableNames = addressNames
                };
            }
            var options = GetBuildOptions(settings.Compression);
            var manifest = BuildPipeline.BuildAssetBundles(stagingPath, builds, options, settings.TargetPlatform);
            if (manifest == null)
                throw new Exception("BuildPipeline.BuildAssetBundles 返回空 manifest（构建失败，请查看编辑器日志）");
            return manifest;
        }

        /// <summary>
        /// 把压缩方式映射为构建选项
        /// </summary>
        /// <param name="compressType">压缩方式</param>
        /// <returns>构建选项</returns>
        public static BuildAssetBundleOptions GetBuildOptions(Quark.AssetBundleCompressType compressType)
        {
            //注意：AssetBundle 的压缩是“整次构建”级别的选项，不能按包体单独设置
            var options = BuildAssetBundleOptions.DeterministicAssetBundle;
            switch (compressType)
            {
                case Quark.AssetBundleCompressType.None:
                    options |= BuildAssetBundleOptions.UncompressedAssetBundle;
                    break;
                case Quark.AssetBundleCompressType.LZMA:
                    //默认即 LZMA
                    break;
                case Quark.AssetBundleCompressType.LZ4:
                case Quark.AssetBundleCompressType.LZ4HC:
                    //2019 只提供 LZ4（无 HC）
                    options |= BuildAssetBundleOptions.ChunkBasedCompression;
                    break;
            }
            return options;
        }

        static void FinalizeBundles(QuarkAssetSettings settings, List<QuarkAssetBundleUnit> units, AssetBundleManifest manifest, string stagingPath, string localPath, string remotePath, List<string> warnings)
        {
            var usedFinalKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(localPath))
                Directory.CreateDirectory(localPath);
            if (!string.IsNullOrEmpty(remotePath))
                Directory.CreateDirectory(remotePath);
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                var provisionalPath = Path.Combine(stagingPath, unit.ProvisionalName);
                if (!File.Exists(provisionalPath))
                    throw new Exception("找不到构建产物：" + provisionalPath);

                var hash = manifest.GetAssetBundleHash(unit.ProvisionalName).ToString();
                unit.BundleHash = hash;
                unit.FinalKey = GetFinalKey(settings, unit, hash, usedFinalKeys);
                usedFinalKeys.Add(unit.FinalKey);

                var deps = manifest.GetAllDependencies(unit.ProvisionalName);
                unit.Dependencies.AddRange(deps);

                var isRemote = unit.ContentSource == QuarkContentSource.Remote;
                var destinationRoot = isRemote ? remotePath : localPath;
                if (string.IsNullOrEmpty(destinationRoot))
                    throw new Exception("远端分组存在，但远端输出目录未配置");
                var destination = Path.Combine(destinationRoot, unit.FinalKey);
                // 复制与 MD5 共用同一次顺序读取，省去 File.Copy 后重新读取目标文件。
                long copiedBytes;
                unit.FileHash = QuarkUtility.CopyFileAndComputeMD5(provisionalPath, destination, out copiedBytes);
                unit.Size = copiedBytes;
            }
            //删除 Unity 生成的 .manifest 文件，避免被误当作产物发布
            foreach (var file in Directory.GetFiles(stagingPath, "*.manifest", SearchOption.TopDirectoryOnly))
                QuarkUtility.DeleteFile(file);
        }

        static string GetFinalKey(QuarkAssetSettings settings, QuarkAssetBundleUnit unit, string hash, HashSet<string> usedKeys)
        {
            var shortHash = hash.Length >= 12 ? hash.Substring(0, 12) : hash;
            var naming = unit.BundleNaming;
            string finalName;
            switch (naming)
            {
                case QuarkBundleNaming.OnlyHash:
                    finalName = shortHash + ".bundle";
                    break;
                case QuarkBundleNaming.AppendHash:
                    finalName = unit.ProvisionalName + "_" + shortHash + ".bundle";
                    break;
                default:
                    finalName = unit.ProvisionalName + ".bundle";
                    break;
            }
            var index = 1;
            while (usedKeys.Contains(finalName))
            {
                finalName = Path.GetFileNameWithoutExtension(finalName) + "_" + index + ".bundle";
                index++;
            }
            return finalName;
        }

        #endregion

        #region 清单

        static QuarkManifest CreateManifest(List<QuarkAssetBundleUnit> units, string buildVersion, int internalBuildVersion, string buildTargetName, Quark.AssetBundleCompressType compression)
        {
            var manifest = new QuarkManifest
            {
                BuildVersion = buildVersion,
                InternalBuildVersion = internalBuildVersion,
                BuildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                BuildTarget = buildTargetName,
                SchemaVersion = QuarkConstants.SCHEMA_VERSION
            };
            //provisional -> finalKey，用于依赖改名
            var keyMap = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < units.Count; i++)
                keyMap[units[i].ProvisionalName] = units[i].FinalKey;

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                var isRemote = unit.ContentSource == QuarkContentSource.Remote;
                var bundle = new QuarkBundle
                {
                    BundleName = unit.FinalKey,
                    BundleKey = unit.FinalKey,
                    BundlePath = unit.GroupName
                };
                for (int d = 0; d < unit.Dependencies.Count; d++)
                {
                    var depProvisional = unit.Dependencies[d];
                    string depKey;
                    if (!keyMap.TryGetValue(depProvisional, out depKey))
                        continue;
                    bundle.DependentBundleKeyList.Add(new QuarkBundleDependentInfo
                    {
                        BundleKey = depKey,
                        BundleName = depKey
                    });
                }
                for (int e = 0; e < unit.Entries.Count; e++)
                {
                    var entry = unit.Entries[e];
                    var type = entry.AssetType;
                    bundle.ObjectList.Add(new QuarkObject
                    {
                        ObjectName = entry.AssetName,
                        ObjectExtension = entry.AssetExtension,
                        ObjectPath = entry.AssetPath,
                        ObjectType = type == null ? string.Empty : type.FullName,
                        BundleName = unit.FinalKey,
                        Address = entry.Address
                    });
                }
                manifest.BundleInfoDict[unit.FinalKey] = new QuarkBundleAsset
                {
                    BundleName = unit.FinalKey,
                    Hash = unit.FileHash,
                    BundleSize = unit.Size,
                    CompressType = compression,
                    Remote = isRemote,
                    GroupName = unit.GroupName,
                    QuarkAssetBundle = bundle
                };
            }
            manifest.BuildHash = ComputeContentHash(manifest);
            return manifest;
        }

        /// <summary>
        /// 计算清单的内容指纹；
        /// 与 v1 的随机 GUID 不同，这里的哈希只由“包体键 + 内容哈希 + 大小”决定，可用于版本比较。
        /// </summary>
        /// <param name="manifest">清单</param>
        /// <returns>内容哈希</returns>
        public static string ComputeContentHash(QuarkManifest manifest)
        {
            if (manifest == null || manifest.BundleInfoDict == null)
                return string.Empty;
            var keys = new List<string>(manifest.BundleInfoDict.Keys);
            keys.Sort(StringComparer.Ordinal);
            var builder = new StringBuilder(keys.Count * 80);
            for (int i = 0; i < keys.Count; i++)
            {
                var bundle = manifest.BundleInfoDict[keys[i]];
                if (bundle == null)
                    continue;
                builder.Append(keys[i]).Append(':').Append(bundle.Hash).Append(':').Append(bundle.BundleSize).Append(';');
            }
            return QuarkUtility.ComputeMD5(builder.ToString());
        }

        static string WriteCatalog(QuarkManifest manifest, string aesKey, string localPath, string remotePath)
        {
            string hash;
            var content = QuarkManifestIO.SerializeWithHash(manifest, aesKey, out hash);
            WriteCatalogFile(localPath, content, hash);
            if (!string.IsNullOrEmpty(remotePath))
                WriteCatalogFile(remotePath, content, hash);
            return hash;
        }

        static void WriteCatalogFile(string folderPath, string content, string hash)
        {
            if (string.IsNullOrEmpty(folderPath))
                return;
            Directory.CreateDirectory(folderPath);
            QuarkManifestIO.WriteAtomic(Path.Combine(folderPath, QuarkConstants.CATALOG_FILE_NAME), content);
            QuarkManifestIO.WriteAtomic(Path.Combine(folderPath, QuarkConstants.CATALOG_HASH_FILE_NAME), hash);
        }

        #endregion

        #region 目录与配置

        /// <summary>
        /// 取工程根目录（Assets 的上级）
        /// </summary>
        /// <returns>绝对路径</returns>
        public static string GetProjectRoot()
        {
            return Directory.GetParent(Application.dataPath).FullName;
        }

        /// <summary>
        /// 随包资源输出目录
        /// </summary>
        /// <param name="settings">配置</param>
        /// <param name="projectRoot">工程根目录</param>
        /// <returns>绝对路径</returns>
        public static string GetLocalOutputPath(QuarkAssetSettings settings, string projectRoot)
        {
            if (settings.CopyToStreamingAssets)
            {
                var relative = settings.StreamingAssetsRelativePath;
                if (string.IsNullOrEmpty(relative))
                    throw new Exception("StreamingAssets 相对目录为空");
                relative = relative.Replace("\\", "/").Trim('/');
                return Path.GetFullPath(Path.Combine(projectRoot, "Assets/StreamingAssets", relative));
            }
            return Path.GetFullPath(Path.Combine(projectRoot, settings.ExpandPath(settings.StagingBuildPath), "local"));
        }

        /// <summary>
        /// 远端产物输出目录
        /// </summary>
        /// <param name="settings">配置</param>
        /// <param name="projectRoot">工程根目录</param>
        /// <returns>绝对路径；未开启远端清单时返回空</returns>
        public static string GetRemoteOutputPath(QuarkAssetSettings settings, string projectRoot)
        {
            if (!settings.BuildRemoteCatalog)
                return string.Empty;
            var relative = settings.ExpandPath(settings.RemoteBuildPath);
            if (string.IsNullOrEmpty(relative))
                return string.Empty;
            return Path.GetFullPath(Path.Combine(projectRoot, relative));
        }

        static void PrepareOutputDirectory(string path, bool clean)
        {
            if (string.IsNullOrEmpty(path))
                return;
            if (clean)
            {
                //只清理看起来像我们自己的目录，绝不递归删除任意路径
                if (!IsSafeToClean(path))
                    throw new Exception("拒绝清空非 Quark 产物目录：" + path);
                if (Directory.Exists(path))
                    Directory.Delete(path, true);
            }
            Directory.CreateDirectory(path);
        }

        static bool IsSafeToClean(string path)
        {
            var full = Path.GetFullPath(path).Replace("\\", "/").TrimEnd('/');
            if (full.Length < 8)
                return false;
            //不允许清到工程根、Assets 根、StreamingAssets 根
            var projectRoot = Path.GetFullPath(GetProjectRoot()).Replace("\\", "/").TrimEnd('/');
            if (string.Equals(full, projectRoot, StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.Equals(full, projectRoot + "/Assets", StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.Equals(full, projectRoot + "/Assets/StreamingAssets", StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        static void SaveReport(QuarkAssetSettings settings, QuarkAssetBuildResult result, string catalogHash)
        {
            var report = QuarkAssetBuildReport.Create(result, settings.TargetPlatform.ToString(), catalogHash);
            var folder = ReportFolder;
            Directory.CreateDirectory(folder);
            var json = QuarkUtility.ToJson(report);
            QuarkUtility.OverwriteTextFile(Path.Combine(folder, REPORT_FILE_NAME), json);
        }

        static void UpdateSettingsAfterBuild(QuarkAssetSettings settings, QuarkAssetBuildResult result, bool persistSettings)
        {
            if (settings == null || !persistSettings)
                return;
            settings.LastBuildVersion = result.BuildVersion;
            settings.LastInternalBuildVersion = result.InternalBuildVersion;
            settings.LastBuildTime = result.BuildTime;
            settings.LastBuildOutputPath = result.LocalOutputPath;
            settings.LastBuildRemotePath = result.RemoteOutputPath;
            settings.LastBuildTotalSize = result.TotalSize;
            if (settings.AutoIncrementInternalVersion)
                settings.InternalBuildVersion = result.InternalBuildVersion + 1;
            settings.SaveSettings();
        }

        static string Sanitize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            var result = QuarkUtility.FormatAssetBundleName(value);
            if (result.Length > 48)
                result = result.Substring(0, 48);
            return result;
        }

        static string ShortGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return "0000";
            return guid.Length >= 4 ? guid.Substring(0, 4) : guid;
        }

        #endregion
    }
}
