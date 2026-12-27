using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;

namespace Quark
{
    /// <summary>
    /// Quark 异步操作句柄基类（非泛型）。提供状态、进度、错误和释放能力。
    /// <para>参考 Addressables 的 AsyncOperationHandle / YooAsset 的 HandleBase：加载 API 返回句柄，
    /// 由句柄管理引用与释放，而不是返回 Coroutine。</para>
    /// </summary>
    public abstract class QuarkOperationHandle : CustomYieldInstruction, IDisposable
    {
        protected AsyncOperationStatus status = AsyncOperationStatus.Processing;
        protected float progress;
        protected string error;
        protected bool released;

        /// <summary>当前状态。</summary>
        public AsyncOperationStatus Status
        {
            get { return status; }
        }

        /// <summary>是否已完成（成功或失败）。</summary>
        public bool IsDone
        {
            get { return status == AsyncOperationStatus.Succeeded || status == AsyncOperationStatus.Failed; }
        }

        /// <summary>是否成功完成。</summary>
        public bool IsSucceeded
        {
            get { return status == AsyncOperationStatus.Succeeded; }
        }

        /// <summary>句柄是否仍然有效（释放后为 false）。</summary>
        public bool IsValid
        {
            get { return !released; }
        }

        /// <summary>是否已释放。</summary>
        public bool IsReleased
        {
            get { return released; }
        }

        /// <summary>0~1 的阶段进度。</summary>
        public float Progress
        {
            get { return progress; }
        }

        /// <summary>失败原因。</summary>
        public string Error
        {
            get { return error; }
        }

        /// <summary>协程等待支持：未完成时 keepWaiting 为 true（仅作为句柄的可选兼容能力，不用于启动加载协程）。</summary>
        public override bool keepWaiting
        {
            get { return !IsDone; }
        }

        /// <summary>释放句柄持有的全部引用。幂等。</summary>
        public abstract bool Release();

        /// <summary>与 YooAsset HandleBase 一致，Dispose 等价于 Release。</summary>
        public void Dispose()
        {
            Release();
        }
    }

    /// <summary>
    /// 带结果的异步操作句柄；对应 Addressables 的 AsyncOperationHandle&lt;T&gt; / YooAsset 的 AssetHandle。
    /// <para>支持 await、yield return、Completed、Status/Progress/Error/Result、Release。</para>
    /// </summary>
    public sealed class QuarkOperationHandle<T> : QuarkOperationHandle, INotifyCompletion, ICriticalNotifyCompletion
    {
        T result;
        Func<bool> releaseAction;
        Action<QuarkOperationHandle<T>> completed;
        Action awaitContinuation;
        Task<T> task;

        internal QuarkOperationHandle()
        {
        }

        /// <summary>操作结果；仅在成功完成后有效。</summary>
        public T Result
        {
            get { return result; }
        }

        /// <summary>完成回调；若订阅时已完成会立即回调。</summary>
        public event Action<QuarkOperationHandle<T>> Completed
        {
            add
            {
                if (value == null)
                    return;
                if (IsDone)
                    InvokeCallback(value);
                else
                    completed += value;
            }
            remove { completed -= value; }
        }

        /// <summary>await 支持：是否已完成。</summary>
        public bool IsCompleted
        {
            get { return IsDone; }
        }

        /// <summary>await 支持：获取等待器。</summary>
        public QuarkOperationHandle<T> GetAwaiter()
        {
            return this;
        }

        /// <summary>await 支持：获取结果。失败时返回默认值，不抛异常（与 YooAsset 语义一致）。</summary>
        public T GetResult()
        {
            return result;
        }

        /// <summary>提供 Task 形式的等待入口，便于 Task.WhenAll 等组合。</summary>
        public Task<T> Task
        {
            get
            {
                if (task == null)
                {
                    var source = new TaskCompletionSource<T>();
                    if (IsDone)
                    {
                        source.TrySetResult(result);
                    }
                    else
                    {
                        completed += op => source.TrySetResult(op.result);
                    }
                    task = source.Task;
                }
                return task;
            }
        }

        /// <summary>await 支持。</summary>
        public void OnCompleted(Action continuation)
        {
            UnsafeOnCompleted(continuation);
        }

        /// <summary>await 支持（不捕获 ExecutionContext）。</summary>
        public void UnsafeOnCompleted(Action continuation)
        {
            if (continuation == null)
                return;
            if (IsDone)
                InvokeContinuation(continuation);
            else
                awaitContinuation += continuation;
        }

        /// <summary>
        /// 释放本次操作持有的引用。成功句柄第一次调用返回 true，重复调用/失败句柄返回 false。
        /// </summary>
        public override bool Release()
        {
            if (released)
                return false;
            if (status != AsyncOperationStatus.Succeeded)
                return false;
            released = true;
            var action = releaseAction;
            releaseAction = null;
            if (action == null)
                return true;
            try
            {
                return action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        internal void SetRelease(Func<bool> action)
        {
            releaseAction = action;
        }

        internal void SetProgress(float value)
        {
            if (IsDone)
                return;
            if (value < 0f)
                value = 0f;
            if (value > 0.999f)
                value = 0.999f;
            if (value > progress)
                progress = value;
        }

        internal void Complete(T value)
        {
            if (IsDone)
                return;
            result = value;
            progress = 1f;
            status = AsyncOperationStatus.Succeeded;
            RaiseCompleted();
        }

        internal void Fail(string message)
        {
            if (IsDone)
                return;
            error = string.IsNullOrEmpty(message) ? "Quark operation failed." : message;
            progress = 1f;
            status = AsyncOperationStatus.Failed;
            RaiseCompleted();
        }

        void RaiseCompleted()
        {
            var handlers = completed;
            completed = null;
            if (handlers != null)
            {
                var list = handlers.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                    InvokeCallback((Action<QuarkOperationHandle<T>>)list[i]);
            }
            var continuation = awaitContinuation;
            awaitContinuation = null;
            if (continuation != null)
                InvokeContinuation(continuation);
        }

        void InvokeCallback(Action<QuarkOperationHandle<T>> callback)
        {
            try
            {
                callback(this);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        void InvokeContinuation(Action continuation)
        {
            try
            {
                continuation();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
