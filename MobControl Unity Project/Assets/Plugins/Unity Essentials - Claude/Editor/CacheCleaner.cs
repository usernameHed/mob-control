using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Keeps the chat's files in the project's Library from growing without end: once per editor session, on a worker
    /// thread, the videos, sent files, drawings, thumbnails and pictures kept there (media/, sent/, drawings/, thumbs/,
    /// pictures/ of Library/UnityEssentials.Claude) are cut back under <see cref="BUDGET_MB"/> together, the least recently
    /// written first, and the offline copies of conversations (thread-*.json) not changed for <see cref="THREAD_DAYS"/>
    /// days are deleted (the dashboard or the local chats give them again). Nothing else is touched: the setup's logs, the
    /// helper apps, the local login's own chats and runs stay.
    /// </summary>
    [InitializeOnLoad]
    internal static class CacheCleaner
    {
        private const long BUDGET_MB = 300;
        private const int THREAD_DAYS = 30;
        private const string DONE_KEY = "UnityEssentials.Claude.CacheCleaned";
        private static readonly string[] Cleaned = { "media", "sent", "drawings", "thumbs", "pictures" };

        static CacheCleaner()
        {
            // once per editor session, not after every script reload
            if (SessionState.GetBool(DONE_KEY, false))
            {
                return;
            }
            SessionState.SetBool(DONE_KEY, true);
            EditorApplication.delayCall += () => Task.Run(Clean);
        }

        private static void Clean()
        {
            try
            {
                TrimFiles(ClaudePaths.Root);
                DropOldThreads(ClaudePaths.Root);
                DropOldThreads(ClaudePaths.GuestRoot);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: the Library's chat files were not cleaned ({e.Message})");
            }
        }

        private static void TrimFiles(string root)
        {
            List<FileInfo> files = new List<FileInfo>();
            foreach (string name in Cleaned)
            {
                DirectoryInfo dir = new DirectoryInfo(Path.Combine(root, name));
                if (dir.Exists)
                {
                    files.AddRange(dir.GetFiles("*", SearchOption.AllDirectories));
                }
            }
            long total = files.Sum(f => f.Length);
            long budget = BUDGET_MB * 1_000_000;
            if (total <= budget)
            {
                return;
            }
            // down to 80% of the budget: the next sessions do not have to delete a file or two each time
            long target = budget * 4 / 5;
            int deleted = 0;
            foreach (FileInfo file in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= target)
                {
                    break;
                }
                try
                {
                    long length = file.Length;
                    file.Delete();
                    total -= length;
                    deleted++;
                }
                catch (Exception)
                {
                    // in use (a video playing): the next one
                }
            }
            Debug.Log($"Claude chat: {deleted} old files of the chat deleted from the Library (kept under {BUDGET_MB} MB)");
        }

        private static void DropOldThreads(string folder)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }
            DateTime before = DateTime.UtcNow.AddDays(-THREAD_DAYS);
            foreach (FileInfo file in new DirectoryInfo(folder).GetFiles("thread-*.json"))
            {
                try
                {
                    if (file.LastWriteTimeUtc < before)
                    {
                        file.Delete();
                    }
                }
                catch (Exception)
                {
                    // read at this moment: kept until next time
                }
            }
            // a copy being written when Unity crashed: its temporary file, never renamed
            foreach (FileInfo file in new DirectoryInfo(folder).GetFiles("*.tmp"))
            {
                try
                {
                    if (file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1))
                    {
                        file.Delete();
                    }
                }
                catch (Exception) { }
            }
        }
    }
}
