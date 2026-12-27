using System;
using System.Collections.Generic;
using UnityEngine;

namespace Quark
{
    internal interface IQuarkBatchTask
    {
        bool IsDone { get; }
        void Tick();
        void Abort(string error);
    }

    /// <summary>
    /// 批量加载任务调度器。
    /// <para>所有批量任务共用一个隐藏驱动的 Update 轮询，不再为每个资源创建一个 Unity 协程。</para>
    /// </summary>
    internal static class QuarkBatchLoadScheduler
    {
        static readonly List<IQuarkBatchTask> tasks = new List<IQuarkBatchTask>();
        static QuarkBatchLoadDriver driver;

        internal static void Enqueue(IQuarkBatchTask task)
        {
            if (task == null || task.IsDone)
                return;
            EnsureDriver();
            tasks.Add(task);
        }

        internal static void Tick()
        {
            var count = tasks.Count;
            for (int i = 0; i < count; i++)
            {
                var task = tasks[i];
                if (task.IsDone)
                    continue;
                try
                {
                    task.Tick();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    try
                    {
                        task.Abort(e.Message);
                    }
                    catch (Exception abortException)
                    {
                        Debug.LogException(abortException);
                    }
                }
            }
            // 一次压缩移除已完成任务，避免逐个 RemoveAt 造成 O(n²) 搬移。
            var write = 0;
            for (int i = 0; i < tasks.Count; i++)
            {
                if (tasks[i].IsDone)
                    continue;
                if (write != i)
                    tasks[write] = tasks[i];
                write++;
            }
            if (write < tasks.Count)
                tasks.RemoveRange(write, tasks.Count - write);
        }

        static void EnsureDriver()
        {
            if (driver != null)
                return;
            var go = new GameObject("QuarkBatchLoadDriver");
            go.hideFlags = HideFlags.HideInHierarchy;
            UnityEngine.Object.DontDestroyOnLoad(go);
            driver = go.AddComponent<QuarkBatchLoadDriver>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            tasks.Clear();
            driver = null;
        }
    }

    internal sealed class QuarkBatchLoadDriver : MonoBehaviour
    {
        void Update()
        {
            QuarkBatchLoadScheduler.Tick();
        }
    }
}
