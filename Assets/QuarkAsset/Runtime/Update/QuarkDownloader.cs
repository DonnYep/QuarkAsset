using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Quark
{
    /// <summary>
    /// 下载结果
    /// </summary>
    public class QuarkDownloadResult
    {
        /// <summary>
        /// 是否全部成功
        /// </summary>
        public bool Success;
        /// <summary>
        /// 任务总数
        /// </summary>
        public int TotalCount;
        /// <summary>
        /// 成功数量
        /// </summary>
        public int SuccessCount;
        /// <summary>
        /// 失败数量
        /// </summary>
        public int FailedCount;
        /// <summary>
        /// 实际下载的字节数
        /// </summary>
        public long DownloadedBytes;
        /// <summary>
        /// 失败的包体
        /// </summary>
        public List<QuarkBundleChange> FailedBundles = new List<QuarkBundleChange>();
        /// <summary>
        /// 是否被取消
        /// </summary>
        public bool Canceled;
        /// <summary>
        /// 错误信息
        /// </summary>
        public string Error;
    }

    /// <summary>
    /// 包体下载器；
    /// <para>特性：并发、超时、失败重试、断点续传、下载后 MD5 校验、临时文件 + 原子替换。</para>
    /// </summary>
    public class QuarkDownloader
    {
        QuarkUpdateSettings settings;
        readonly List<QuarkBundleChange> tasks = new List<QuarkBundleChange>();
        readonly List<Coroutine> runningCoroutines = new List<Coroutine>();
        readonly List<QuarkBundleChange> failedBundles = new List<QuarkBundleChange>();
        readonly Dictionary<QuarkBundleChange, long> activeBytes = new Dictionary<QuarkBundleChange, long>();
        int taskCursor;
        int activeCount;
        int completedCount;
        int successCount;
        long completedBytes;
        long totalBytes;
        long activeBytesTotal;
        float lastProgressReportTime;
        bool canceled;
        bool running;

        /// <summary>
        /// 单个包体开始下载
        /// </summary>
        public event Action<QuarkBundleChange> OnTaskStarted;
        /// <summary>
        /// 单个包体下载进度（0-1）
        /// </summary>
        public event Action<QuarkBundleChange, float> OnTaskProgress;
        /// <summary>
        /// 单个包体下载完成
        /// </summary>
        public event Action<QuarkBundleChange> OnTaskCompleted;
        /// <summary>
        /// 单个包体下载失败
        /// </summary>
        public event Action<QuarkBundleChange, string> OnTaskFailed;
        /// <summary>
        /// 整体进度（已完成任务数 / 任务总数 / 已下载字节 / 总字节）
        /// </summary>
        public event Action<int, int, long, long> OnProgress;
        /// <summary>
        /// 全部完成
        /// </summary>
        public event Action<QuarkDownloadResult> OnCompleted;

        /// <summary>
        /// 是否正在下载
        /// </summary>
        public bool IsRunning
        {
            get { return running; }
        }

        /// <summary>
        /// 开始下载；
        /// </summary>
        /// <param name="changes">需要下载的包体</param>
        /// <param name="updateSettings">更新配置</param>
        public void Start(IList<QuarkBundleChange> changes, QuarkUpdateSettings updateSettings)
        {
            if (running)
            {
                QuarkUtility.LogWarning("QuarkDownloader 已经在运行");
                return;
            }
            if (changes == null || changes.Count == 0)
            {
                Complete(true, string.Empty);
                return;
            }
            settings = updateSettings;
            if (settings == null)
            {
                Complete(false, "下载配置为空");
                return;
            }
            tasks.Clear();
            if (tasks.Capacity < changes.Count)
                tasks.Capacity = changes.Count;
            for (int i = 0; i < changes.Count; i++)
            {
                if (changes[i] != null && changes[i].RequireDownload && !string.IsNullOrEmpty(changes[i].Url))
                    tasks.Add(changes[i]);
            }
            if (tasks.Count == 0)
            {
                Complete(true, string.Empty);
                return;
            }
            ResetState();
            running = true;
            ApplySettingsDefaults();
            PrepareTargetDirectories();
            var coroutine = QuarkUtility.Unity.StartCoroutine(Run());
            runningCoroutines.Add(coroutine);
        }

        /// <summary>
        /// 取消下载
        /// </summary>
        public void Cancel()
        {
            if (!running)
                return;
            canceled = true;
            for (int i = 0; i < runningCoroutines.Count; i++)
            {
                if (runningCoroutines[i] != null)
                    QuarkUtility.Unity.StopCoroutine(runningCoroutines[i]);
            }
        }

        void ResetState()
        {
            taskCursor = 0;
            activeCount = 0;
            completedCount = 0;
            successCount = 0;
            completedBytes = 0;
            totalBytes = 0;
            activeBytesTotal = 0;
            lastProgressReportTime = -1f;
            canceled = false;
            failedBundles.Clear();
            runningCoroutines.Clear();
            activeBytes.Clear();
            for (int i = 0; i < tasks.Count; i++)
                totalBytes += tasks[i].Size;
        }

        void PrepareTargetDirectories()
        {
            var folders = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tasks.Count; i++)
            {
                var targetPath = settings.GetBundlePath(tasks[i].BundleKey);
                var folder = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(folder) && folders.Add(folder))
                    Directory.CreateDirectory(folder);
            }
        }

        void ApplySettingsDefaults()
        {
            if (settings.MaxConcurrentDownloads <= 0)
                settings.MaxConcurrentDownloads = 1;
            if (settings.TimeoutSeconds <= 0)
                settings.TimeoutSeconds = 30;
            if (settings.RetryCount < 0)
                settings.RetryCount = 0;
        }

        IEnumerator Run()
        {
            while (taskCursor < tasks.Count || activeCount > 0)
            {
                if (canceled)
                {
                    Complete(false, "下载已取消");
                    yield break;
                }
                while (activeCount < settings.MaxConcurrentDownloads && taskCursor < tasks.Count)
                {
                    var task = tasks[taskCursor++];
                    var coroutine = QuarkUtility.Unity.StartCoroutine(DownloadTask(task));
                    runningCoroutines.Add(coroutine);
                }
                ReportProgress(false);
                yield return null;
            }
            ReportProgress(true);
            var result = BuildResult();
            running = false;
            if (OnCompleted != null)
                OnCompleted(result);
        }

        IEnumerator DownloadTask(QuarkBundleChange task)
        {
            activeCount++;
            if (OnTaskStarted != null)
                OnTaskStarted(task);
            var success = false;
            var error = string.Empty;
            var tmpPath = settings.GetDownloadingPath(task.BundleKey);
            var targetPath = settings.GetBundlePath(task.BundleKey);

            var attempts = settings.RetryCount + 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (canceled)
                    break;
                if (attempt > 0)
                {
                    var wait = Mathf.Max(0f, settings.RetryIntervalSeconds) * attempt;
                    if (wait > 0f)
                        yield return new WaitForSeconds(wait);
                    QuarkUtility.LogWarning(string.Format("重试下载 {0}（第 {1} 次）", task.BundleKey, attempt));
                }
                yield return DownloadOnce(task, tmpPath, targetPath, attempt == 0, (ok, err) =>
                {
                    success = ok;
                    error = err;
                });
                if (success)
                    break;
                // 内容损坏（截断/内容错误）时不再续传，直接整包重下
                if (File.Exists(tmpPath))
                    QuarkUtility.DeleteFile(tmpPath);
            }

            activeCount--;
            completedCount++;
            ClearActiveBytes(task);
            if (success)
            {
                successCount++;
                completedBytes += task.Size;
                if (OnTaskCompleted != null)
                    OnTaskCompleted(task);
            }
            else
            {
                failedBundles.Add(task);
                if (OnTaskFailed != null)
                    OnTaskFailed(task, error);
            }
            ReportProgress(true);
        }

        IEnumerator DownloadOnce(QuarkBundleChange task, string tmpPath, string targetPath, bool allowResume, Action<bool, string> onResult)
        {
            long resumeOffset = 0;
            if (allowResume && File.Exists(tmpPath))
            {
                try
                {
                    resumeOffset = new FileInfo(tmpPath).Length;
                }
                catch
                {
                    resumeOffset = 0;
                }
                if (resumeOffset >= task.Size)
                {
                    QuarkUtility.DeleteFile(tmpPath);
                    resumeOffset = 0;
                }
            }

            UnityWebRequest request = null;
            UnityWebRequestAsyncOperation operation = null;
            //创建请求（这里不能包含 yield，否则不能带 catch）
            try
            {
                request = UnityWebRequest.Get(task.Url);
                request.timeout = settings.TimeoutSeconds;
                request.downloadHandler = new DownloadHandlerFile(tmpPath, resumeOffset > 0);
                if (resumeOffset > 0)
                    request.SetRequestHeader("Range", "bytes=" + resumeOffset + "-");
                operation = request.SendWebRequest();
            }
            catch (Exception e)
            {
                if (request != null)
                    request.Dispose();
                onResult(false, e.Message);
                yield break;
            }

            var lastReportTime = 0f;
            while (operation != null && !operation.isDone)
            {
                if (canceled)
                    request.Abort();
                var now = Time.realtimeSinceStartup;
                if (now - lastReportTime > 0.1f)
                {
                    lastReportTime = now;
                    var progress = task.Size > 0
                        ? Mathf.Clamp01((resumeOffset + (long)request.downloadedBytes) / (float)task.Size)
                        : request.downloadProgress;
                    if (OnTaskProgress != null)
                        OnTaskProgress(task, progress);
                    SetActiveBytes(task, resumeOffset + (long)request.downloadedBytes);
                    ReportProgress(false);
                }
                yield return null;
            }

            if (canceled)
            {
                request.Dispose();
                onResult(false, "已取消");
                yield break;
            }

            var success = false;
            var error = string.Empty;
            try
            {
                if (!request.isNetworkError && !request.isHttpError)
                {
                    // 服务端忽略 Range 时（返回 200），append 出来的文件是坏的，必须重下
                    var rangeIgnored = resumeOffset > 0 && request.responseCode != 206;
                    if (rangeIgnored)
                    {
                        QuarkUtility.DeleteFile(tmpPath);
                        error = "服务端不支持断点续传，将重新下载";
                    }
                    else
                    {
                        string reason;
                        if (QuarkLocalStorage.VerifyFile(tmpPath, task.Size, task.Hash, out reason))
                        {
                            if (File.Exists(targetPath))
                                File.Delete(targetPath);
                            File.Move(tmpPath, targetPath);
                            success = true;
                        }
                        else
                        {
                            error = string.IsNullOrEmpty(reason) ? "下载内容校验失败" : reason;
                            if (settings.DeleteBrokenFiles)
                                QuarkUtility.DeleteFile(tmpPath);
                        }
                    }
                }
                else
                {
                    error = string.IsNullOrEmpty(request.error) ? ("HTTP " + request.responseCode) : request.error;
                    if (settings.DeleteBrokenFiles)
                        QuarkUtility.DeleteFile(tmpPath);
                }
            }
            catch (Exception e)
            {
                error = e.Message;
                success = false;
            }
            finally
            {
                request.Dispose();
            }
            onResult(success, error);
        }

        void ReportProgress(bool force)
        {
            // 全局进度事件限频到约 20Hz；完成/失败时强制上报最终值。
            var now = Time.realtimeSinceStartup;
            if (!force && now - lastProgressReportTime < 0.05f)
                return;
            lastProgressReportTime = now;
            var downloaded = completedBytes + activeBytesTotal;
            if (OnProgress != null)
                OnProgress(completedCount, tasks.Count, downloaded, totalBytes);
        }

        void SetActiveBytes(QuarkBundleChange task, long bytes)
        {
            long previous;
            if (activeBytes.TryGetValue(task, out previous))
            {
                activeBytes[task] = bytes;
                activeBytesTotal += bytes - previous;
            }
            else
            {
                activeBytes.Add(task, bytes);
                activeBytesTotal += bytes;
            }
        }

        void ClearActiveBytes(QuarkBundleChange task)
        {
            long previous;
            if (activeBytes.TryGetValue(task, out previous))
            {
                activeBytes.Remove(task);
                activeBytesTotal -= previous;
            }
        }

        QuarkDownloadResult BuildResult()
        {
            return new QuarkDownloadResult
            {
                Success = failedBundles.Count == 0 && !canceled,
                TotalCount = tasks.Count,
                SuccessCount = successCount,
                FailedCount = failedBundles.Count,
                DownloadedBytes = completedBytes,
                FailedBundles = new List<QuarkBundleChange>(failedBundles),
                Canceled = canceled,
                Error = failedBundles.Count == 0 ? string.Empty : "部分包体下载失败"
            };
        }

        void Complete(bool success, string error)
        {
            running = false;
            var result = new QuarkDownloadResult
            {
                Success = success,
                TotalCount = tasks.Count,
                SuccessCount = success ? tasks.Count : 0,
                FailedCount = success ? 0 : tasks.Count,
                Error = error
            };
            if (OnCompleted != null)
                OnCompleted(result);
        }
    }
}
