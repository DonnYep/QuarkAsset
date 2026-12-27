using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Quark.Asset;
using UnityEngine;
using UnityEngine.Networking;

namespace Quark
{
    /// <summary>
    /// 热更新流程的状态
    /// </summary>
    public enum QuarkUpdateState
    {
        /// <summary>
        /// 空闲
        /// </summary>
        Idle = 0,
        /// <summary>
        /// 正在检查更新
        /// </summary>
        Checking = 1,
        /// <summary>
        /// 正在下载
        /// </summary>
        Downloading = 2,
        /// <summary>
        /// 已完成
        /// </summary>
        Completed = 3,
        /// <summary>
        /// 失败
        /// </summary>
        Failed = 4
    }

    /// <summary>
    /// 更新进度
    /// </summary>
    public class QuarkUpdateProgress
    {
        /// <summary>
        /// 已完成任务数
        /// </summary>
        public int CompletedCount;
        /// <summary>
        /// 任务总数
        /// </summary>
        public int TotalCount;
        /// <summary>
        /// 已下载字节
        /// </summary>
        public long DownloadedBytes;
        /// <summary>
        /// 总字节
        /// </summary>
        public long TotalBytes;
        /// <summary>
        /// 当前正在处理的包体
        /// </summary>
        public string CurrentBundle;

        /// <summary>
        /// 0-1 的整体进度
        /// </summary>
        public float Progress
        {
            get
            {
                if (TotalBytes > 0)
                    return Mathf.Clamp01(DownloadedBytes / (float)TotalBytes);
                if (TotalCount > 0)
                    return Mathf.Clamp01(CompletedCount / (float)TotalCount);
                return 0f;
            }
        }
    }

    /// <summary>
    /// 更新结果
    /// </summary>
    public class QuarkUpdateResult
    {
        /// <summary>
        /// 是否成功
        /// </summary>
        public bool Success;
        /// <summary>
        /// 是否被取消
        /// </summary>
        public bool Canceled;
        /// <summary>
        /// 下载的包体数量
        /// </summary>
        public int DownloadedCount;
        /// <summary>
        /// 下载的字节数
        /// </summary>
        public long DownloadedBytes;
        /// <summary>
        /// 删除的过期包体数量
        /// </summary>
        public int RemovedCount;
        /// <summary>
        /// 失败的包体
        /// </summary>
        public List<QuarkBundleChange> FailedBundles = new List<QuarkBundleChange>();
        /// <summary>
        /// 错误信息
        /// </summary>
        public string Error;
        /// <summary>
        /// 安装后的清单
        /// </summary>
        public QuarkManifest Manifest;
    }

    /// <summary>
    ///  热更新管理器；
    /// <para>职责：拉取远端清单 → 与本地清单/本地文件比对 → 下载差异 → 校验 → 安装清单。</para>
    /// <para>与 v1 的区别：用清单哈希 + 包体 MD5 做校验，而不是只看 HTTP Content-Length。</para>
    /// </summary>
    public class QuarkUpdateManager
    {
        QuarkUpdateSettings settings;
        QuarkDownloader downloader;
        Coroutine checkCoroutine;
        QuarkUpdateState state = QuarkUpdateState.Idle;

        /// <summary>
        /// 更新配置
        /// </summary>
        public QuarkUpdateSettings Settings
        {
            get { return settings; }
            set { settings = value; }
        }

        /// <summary>
        /// 当前状态
        /// </summary>
        public QuarkUpdateState State
        {
            get { return state; }
        }

        /// <summary>
        /// 本地清单
        /// </summary>
        public QuarkManifest LocalManifest { get; private set; }

        /// <summary>
        /// 远端清单
        /// </summary>
        public QuarkManifest RemoteManifest { get; private set; }

        /// <summary>
        /// 最近一次生成的更新计划
        /// </summary>
        public QuarkUpdatePlan Plan { get; private set; }

        /// <summary>
        /// 检查阶段变化（阶段名 / 0-1 进度）
        /// </summary>
        public event Action<string, float> OnCheckProgress;
        /// <summary>
        /// 检查完成
        /// </summary>
        public event Action<QuarkUpdatePlan> OnCheckCompleted;
        /// <summary>
        /// 更新进度
        /// </summary>
        public event Action<QuarkUpdateProgress> OnUpdateProgress;
        /// <summary>
        /// 更新完成
        /// </summary>
        public event Action<QuarkUpdateResult> OnUpdateCompleted;
        /// <summary>
        /// 出错
        /// </summary>
        public event Action<string> OnError;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="updateSettings">更新配置</param>
        public QuarkUpdateManager(QuarkUpdateSettings updateSettings)
        {
            settings = updateSettings;
        }

        /// <summary>
        /// 检查更新；
        /// 会下载远端清单与哈希文件，并与本地清单、本地文件做比对。
        /// </summary>
        public void CheckForUpdates()
        {
            if (state == QuarkUpdateState.Checking || state == QuarkUpdateState.Downloading)
            {
                QuarkUtility.LogWarning("QuarkUpdateManager 正在处理中，忽略本次检查");
                return;
            }
            var error = "settings 未配置";
            if (settings == null || !settings.Validate(out error))
            {
                Fail(error);
                return;
            }
            state = QuarkUpdateState.Checking;
            //清单若经过加密，v1 loader 也需要同一密钥
            QuarkUtility.DefaultManifestAesKey = settings.AesKey ?? string.Empty;
            QuarkUtility.Unity.CheckCoroutineProvider();
            checkCoroutine = QuarkUtility.Unity.StartCoroutine(EnumCheckForUpdates());
        }

        /// <summary>
        /// 按当前计划开始更新；
        /// 必须先调用 <see cref="CheckForUpdates"/> 并取得 <see cref="Plan"/>。
        /// </summary>
        public void StartUpdate()
        {
            if (Plan == null)
            {
                Fail("尚未生成更新计划，请先检查更新");
                return;
            }
            if (state == QuarkUpdateState.Downloading)
            {
                QuarkUtility.LogWarning("QuarkUpdateManager 正在下载中");
                return;
            }
            var downloadChanges = Plan.GetDownloadChanges();
            var missingLocalBundles = CollectMissingLocalBundles(Plan);
            if (missingLocalBundles.Count > 0)
            {
                // 随包资源在本次运行中无法通过热更补齐，属于包体不完整，直接报错更诚实
                Fail(string.Format("有 {0} 个随包资源缺失，需要重新安装应用", missingLocalBundles.Count));
                return;
            }
            if (downloadChanges.Count == 0)
            {
                Install(0, 0);
                return;
            }
            state = QuarkUpdateState.Downloading;
            downloader = new QuarkDownloader();
            downloader.OnProgress += OnDownloadProgress;
            downloader.OnCompleted += OnDownloadCompleted;
            downloader.Start(downloadChanges, settings);
        }

        /// <summary>
        /// 取消当前操作
        /// </summary>
        public void Cancel()
        {
            if (checkCoroutine != null)
            {
                QuarkUtility.Unity.StopCoroutine(checkCoroutine);
                checkCoroutine = null;
            }
            if (downloader != null && downloader.IsRunning)
                downloader.Cancel();
            if (state == QuarkUpdateState.Checking || state == QuarkUpdateState.Downloading)
                state = QuarkUpdateState.Idle;
        }

        /// <summary>
        /// 载入本地清单；
        /// </summary>
        /// <param name="error">错误信息</param>
        /// <returns>是否存在本地清单</returns>
        public bool LoadLocalManifest(out string error)
        {
            QuarkManifest manifest;
            string hash;
            var result = QuarkManifestIO.TryLoadLocal(settings, out manifest, out hash, out error);
            LocalManifest = manifest;
            return result;
        }

        /// <summary>
        /// 取本地已安装清单的哈希（用于展示）
        /// </summary>
        public string GetLocalCatalogHash()
        {
            if (settings == null)
                return string.Empty;
            string hash;
            if (QuarkManifestIO.TryReadText(settings.GetCatalogHashPath(), out hash))
                return hash.Trim();
            return LocalManifest == null ? string.Empty : LocalManifest.BuildHash;
        }

        IEnumerator EnumCheckForUpdates()
        {
            ReportCheck("读取本地清单", 0.05f);
            yield return null;

            string localError;
            QuarkManifest local;
            string localHash;
            var hasLocal = QuarkManifestIO.TryLoadLocal(settings, out local, out localHash, out localError);
            LocalManifest = hasLocal ? local : null;
            if (!hasLocal && !string.IsNullOrEmpty(localError))
            {
                // 本地清单损坏：不阻断更新，但要提示
                QuarkUtility.LogWarning("本地清单不可用，将按首次安装处理：" + localError);
            }

            ReportCheck("下载远端清单哈希", 0.2f);
            var hashUrl = settings.GetRemoteUrl(QuarkConstants.CATALOG_HASH_FILE_NAME);
            string remoteHash = null;
            string downloadError = null;
            yield return DownloadText(hashUrl, (ok, text, err) =>
            {
                if (ok)
                    remoteHash = text.Trim();
                else
                    downloadError = err;
            });
            if (remoteHash == null)
            {
                Fail("下载远端清单哈希失败：" + downloadError);
                yield break;
            }

            ReportCheck("下载远端清单", 0.4f);
            var catalogUrl = settings.GetRemoteUrl(QuarkConstants.CATALOG_FILE_NAME);
            string remoteCatalog = null;
            yield return DownloadText(catalogUrl, (ok, text, err) =>
            {
                if (ok)
                    remoteCatalog = text;
                else
                    downloadError = err;
            });
            if (remoteCatalog == null)
            {
                Fail("下载远端清单失败：" + downloadError);
                yield break;
            }

            ReportCheck("解析远端清单", 0.6f);
            QuarkManifest remote;
            string parseError;
            if (!QuarkManifestIO.TryParse(remoteCatalog, settings.AesKey, out remote, out parseError))
            {
                Fail(parseError);
                yield break;
            }
            RemoteManifest = remote;
            if (remote.SchemaVersion > QuarkConstants.SCHEMA_VERSION)
                QuarkUtility.LogWarning("远端清单结构版本较新，可能包含当前客户端不支持的内容：" + remote.SchemaVersion);

            var plan = QuarkUpdatePlanBuilder.Build(remote, LocalManifest, settings, remoteHash, hasLocal ? localHash : string.Empty, settings.VerifyLocalBundles);
            Plan = plan;

            if (settings.VerifyLocalBundles)
            {
                ReportCheck("校验本地文件", 0.7f);
                yield return VerifyUnchangedBundles(plan);
            }

            plan.RecalculateSize();
            checkCoroutine = null;
            state = QuarkUpdateState.Idle;
            ReportCheck("检查完成", 1f);
            if (OnCheckCompleted != null)
                OnCheckCompleted(plan);
        }

        IEnumerator VerifyUnchangedBundles(QuarkUpdatePlan plan)
        {
            var count = 0;
            for (int i = 0; i < plan.Changes.Count; i++)
            {
                if (plan.Changes[i].State == QuarkBundleUpdateState.Unchanged)
                    count++;
            }
            if (count == 0)
                yield break;
            var index = 0;
            for (int i = 0; i < plan.Changes.Count; i++)
            {
                var change = plan.Changes[i];
                if (change.State != QuarkBundleUpdateState.Unchanged)
                    continue;
                index++;
                string path;
                if (!QuarkLocalStorage.TryGetExistingPath(settings, change.BundleKey, out path))
                {
                    change.State = change.Remote ? QuarkBundleUpdateState.Added : QuarkBundleUpdateState.Corrupted;
                    if (!change.Remote)
                        plan.Warnings.Add("随包资源缺失：" + change.BundleKey);
                }
                else
                {
                    string reason;
                    if (!QuarkLocalStorage.VerifyFile(path, change.Size, change.Hash, out reason))
                    {
                        change.State = QuarkBundleUpdateState.Corrupted;
                        plan.Warnings.Add(string.Format("{0} 本地校验失败：{1}", change.BundleKey, reason));
                    }
                }
                if ((index & 3) == 0)
                {
                    ReportCheck("校验本地文件", 0.7f + 0.3f * index / count);
                    yield return null;
                }
            }
        }

        List<QuarkBundleChange> CollectMissingLocalBundles(QuarkUpdatePlan plan)
        {
            var list = new List<QuarkBundleChange>();
            for (int i = 0; i < plan.Changes.Count; i++)
            {
                var change = plan.Changes[i];
                if (!change.Remote && (change.State == QuarkBundleUpdateState.Added
                    || change.State == QuarkBundleUpdateState.Changed
                    || change.State == QuarkBundleUpdateState.Corrupted))
                    list.Add(change);
            }
            return list;
        }

        void OnDownloadProgress(int completed, int total, long downloadedBytes, long totalBytes)
        {
            if (OnUpdateProgress == null)
                return;
            OnUpdateProgress(new QuarkUpdateProgress
            {
                CompletedCount = completed,
                TotalCount = total,
                DownloadedBytes = downloadedBytes,
                TotalBytes = totalBytes
            });
        }

        void OnDownloadCompleted(QuarkDownloadResult result)
        {
            if (result.Canceled)
            {
                state = QuarkUpdateState.Idle;
                if (OnUpdateCompleted != null)
                {
                    OnUpdateCompleted(new QuarkUpdateResult
                    {
                        Success = false,
                        Canceled = true,
                        Error = "下载已取消",
                        DownloadedCount = result.SuccessCount,
                        DownloadedBytes = result.DownloadedBytes,
                        FailedBundles = result.FailedBundles
                    });
                }
                return;
            }
            if (!result.Success)
            {
                state = QuarkUpdateState.Failed;
                var message = string.Format("下载失败：{0}/{1} 个包体未完成", result.FailedCount, result.TotalCount);
                if (OnError != null)
                    OnError(message);
                if (OnUpdateCompleted != null)
                {
                    OnUpdateCompleted(new QuarkUpdateResult
                    {
                        Success = false,
                        Error = message,
                        DownloadedCount = result.SuccessCount,
                        DownloadedBytes = result.DownloadedBytes,
                        FailedBundles = result.FailedBundles
                    });
                }
                return;
            }
            Install(result.SuccessCount, result.DownloadedBytes);
        }

        void Install(int downloadedCount, long downloadedBytes)
        {
            var removed = 0;
            if (settings.DeleteObsoleteBundles && Plan != null)
            {
                for (int i = 0; i < Plan.Changes.Count; i++)
                {
                    var change = Plan.Changes[i];
                    if (change.State != QuarkBundleUpdateState.Removed)
                        continue;
                    QuarkLocalStorage.DeleteBundle(settings, change.BundleKey);
                    removed++;
                }
            }
            string error;
            var manifest = Plan.RemoteManifest;
            if (!QuarkManifestIO.SaveLocal(settings, manifest, out error))
            {
                state = QuarkUpdateState.Failed;
                if (OnError != null)
                    OnError(error);
                if (OnUpdateCompleted != null)
                    OnUpdateCompleted(new QuarkUpdateResult { Success = false, Error = error });
                return;
            }
            LocalManifest = manifest;
            RemoteManifest = null;
            CheckCompletedPlan();
            state = QuarkUpdateState.Completed;
            var result = new QuarkUpdateResult
            {
                Success = true,
                DownloadedCount = downloadedCount,
                DownloadedBytes = downloadedBytes,
                RemovedCount = removed,
                Manifest = manifest
            };
            if (OnUpdateCompleted != null)
                OnUpdateCompleted(result);
        }

        void CheckCompletedPlan()
        {
            // 安装完成后清单已过期，清掉避免误用
            Plan = null;
        }

        void Fail(string error)
        {
            state = QuarkUpdateState.Failed;
            checkCoroutine = null;
            if (OnError != null)
                OnError(error);
            if (OnCheckCompleted != null)
                OnCheckCompleted(null);
        }

        void ReportCheck(string phase, float progress)
        {
            if (OnCheckProgress != null)
                OnCheckProgress(phase, progress);
        }

        IEnumerator DownloadText(string url, Action<bool, string, string> onDone)
        {
            if (string.IsNullOrEmpty(url))
            {
                onDone(false, null, "地址为空");
                yield break;
            }
            UnityWebRequest request = null;
            UnityWebRequestAsyncOperation operation = null;
            //创建请求（这里不能包含 yield，否则不能带 catch）
            try
            {
                request = UnityWebRequest.Get(url);
                request.timeout = settings.TimeoutSeconds;
                operation = request.SendWebRequest();
            }
            catch (Exception e)
            {
                if (request != null)
                    request.Dispose();
                onDone(false, null, e.Message);
                yield break;
            }
            while (operation != null && !operation.isDone)
                yield return null;

            var ok = false;
            string text = null;
            string error = null;
            try
            {
                if (!request.isNetworkError && !request.isHttpError)
                {
                    ok = true;
                    text = request.downloadHandler.text;
                }
                else
                {
                    error = string.IsNullOrEmpty(request.error) ? ("HTTP " + request.responseCode) : request.error;
                }
            }
            catch (Exception e)
            {
                ok = false;
                error = e.Message;
            }
            finally
            {
                request.Dispose();
            }
            onDone(ok, text, error);
        }
    }
}
