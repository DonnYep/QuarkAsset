using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Quark.Asset;
using UnityEngine;

namespace Quark
{
    /// <summary>
    /// 本地包体的定位与校验工具
    /// </summary>
    public static class QuarkLocalStorage
    {
        /// <summary>
        /// 查找包体在本地实际存在的文件；
        /// 先查持久化目录（热更后的版本），再查随包目录。
        /// </summary>
        /// <param name="settings">更新配置</param>
        /// <param name="bundleKey">包体键名</param>
        /// <param name="path">找到的路径</param>
        /// <returns>是否存在</returns>
        public static bool TryGetExistingPath(QuarkUpdateSettings settings, string bundleKey, out string path)
        {
            path = string.Empty;
            if (settings == null || string.IsNullOrEmpty(bundleKey))
                return false;
            var persistentPath = settings.GetBundlePath(bundleKey);
            if (File.Exists(persistentPath))
            {
                path = persistentPath;
                return true;
            }
            var streamingPath = settings.GetStreamingBundlePath(bundleKey);
            if (!string.IsNullOrEmpty(streamingPath) && File.Exists(streamingPath))
            {
                path = streamingPath;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 校验收本地文件；
        /// 同时校验长度与 MD5——v1 只比较远端 HEAD 的 Content-Length，无法发现内容损坏。
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <param name="expectedSize">期望大小</param>
        /// <param name="expectedHash">期望 MD5（十六进制小写）</param>
        /// <param name="reason">失败原因</param>
        /// <returns>是否通过</returns>
        public static bool VerifyFile(string filePath, long expectedSize, string expectedHash, out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrEmpty(filePath))
            {
                reason = "文件不存在";
                return false;
            }
            try
            {
                // 一次打开完成大小检查与 MD5；大文件由 64KB 顺序缓冲流式读取。
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
                {
                    var actualSize = stream.Length;
                    if (expectedSize > 0 && actualSize != expectedSize)
                    {
                        reason = string.Format("大小不匹配（期望 {0}，实际 {1}）", expectedSize, actualSize);
                        return false;
                    }
                    if (!string.IsNullOrEmpty(expectedHash))
                    {
                        var actualHash = QuarkUtility.ComputeStreamMD5(stream);
                        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                        {
                            reason = string.Format("MD5 不匹配（期望 {0}，实际 {1}）", expectedHash, actualHash);
                            return false;
                        }
                    }
                }
                return true;
            }
            catch (FileNotFoundException)
            {
                reason = "文件不存在";
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                reason = "文件不存在";
                return false;
            }
            catch (Exception e)
            {
                reason = "无法读取文件：" + e.Message;
                return false;
            }
        }

        /// <summary>
        /// 删除本地包体（含下载临时文件）
        /// </summary>
        /// <param name="settings">更新配置</param>
        /// <param name="bundleKey">包体键名</param>
        public static void DeleteBundle(QuarkUpdateSettings settings, string bundleKey)
        {
            if (settings == null || string.IsNullOrEmpty(bundleKey))
                return;
            var path = settings.GetBundlePath(bundleKey);
            QuarkUtility.DeleteFile(path);
            QuarkUtility.DeleteFile(path + QuarkConstants.DOWNLOADING_EXTENSION);
        }
    }

    /// <summary>
    /// 本地文件校验结果
    /// </summary>
    public class QuarkLocalVerifyResult
    {
        /// <summary>
        /// 校验过的包体数量
        /// </summary>
        public int CheckedCount;
        /// <summary>
        /// 缺失或损坏的包体
        /// </summary>
        public List<QuarkBundleChange> InvalidBundles = new List<QuarkBundleChange>();
        /// <summary>
        /// 校验过程中出现的非致命错误
        /// </summary>
        public List<string> Messages = new List<string>();
        /// <summary>
        /// 是否完成
        /// </summary>
        public bool Completed;
    }

    /// <summary>
    /// 本地包体校验器；
    /// 逐帧分批计算 MD5，避免一次性阻塞主线程。
    /// </summary>
    public static class QuarkLocalVerifier
    {
        /// <summary>
        /// 校验清单中所有本地包体；
        /// </summary>
        /// <param name="manifest">本地清单</param>
        /// <param name="settings">更新配置</param>
        /// <param name="onProgress">进度回调（已完成数 / 总数 / 当前包体名）</param>
        /// <param name="onDone">完成回调</param>
        public static IEnumerator Verify(QuarkManifest manifest, QuarkUpdateSettings settings, Action<int, int, string> onProgress, Action<QuarkLocalVerifyResult> onDone)
        {
            var result = new QuarkLocalVerifyResult();
            if (manifest == null || manifest.BundleInfoDict == null)
            {
                result.Completed = true;
                if (onDone != null)
                    onDone(result);
                yield break;
            }
            var total = manifest.BundleInfoDict.Count;
            var index = 0;
            foreach (var pair in manifest.BundleInfoDict)
            {
                var bundleKey = pair.Key;
                var bundle = pair.Value;
                index++;
                if (bundle == null)
                {
                    result.Messages.Add("清单条目为空：" + bundleKey);
                    continue;
                }
                string path;
                string reason;
                if (!QuarkLocalStorage.TryGetExistingPath(settings, bundleKey, out path))
                {
                    result.InvalidBundles.Add(CreateChange(bundleKey, bundle, settings, bundle.Remote ? QuarkBundleUpdateState.Added : QuarkBundleUpdateState.Corrupted));
                    if (!bundle.Remote)
                        result.Messages.Add("随包资源缺失：" + bundleKey);
                }
                else if (!QuarkLocalStorage.VerifyFile(path, bundle.BundleSize, bundle.Hash, out reason))
                {
                    result.InvalidBundles.Add(CreateChange(bundleKey, bundle, settings, QuarkBundleUpdateState.Corrupted));
                    result.Messages.Add(string.Format("{0} 校验失败：{1}", bundleKey, reason));
                }
                result.CheckedCount = index;
                if (onProgress != null)
                    onProgress(index, total, bundleKey);
                //每 4 个包让出一帧，兼顾速度与卡顿
                if ((index & 3) == 0)
                    yield return null;
            }
            result.Completed = true;
            if (onDone != null)
                onDone(result);
        }

        static QuarkBundleChange CreateChange(string bundleKey, QuarkBundleAsset bundle, QuarkUpdateSettings settings, QuarkBundleUpdateState state)
        {
            return new QuarkBundleChange
            {
                BundleKey = bundleKey,
                BundleName = bundle.QuarkAssetBundle != null ? bundle.QuarkAssetBundle.BundleName : bundleKey,
                Url = bundle.Remote ? settings.GetRemoteUrl(bundleKey) : string.Empty,
                LocalPath = settings.GetBundlePath(bundleKey),
                Size = bundle.BundleSize,
                Hash = bundle.Hash,
                Remote = bundle.Remote,
                State = state
            };
        }
    }
}
