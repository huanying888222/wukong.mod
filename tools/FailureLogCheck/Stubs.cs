using System;
using System.Collections.Generic;

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        static readonly object Sync = new();
        static readonly List<string> _lines = new();
        public static bool Throw;

        public static void Clear()
        {
            lock (Sync) _lines.Clear();
        }

        public static string[] Lines
        {
            get { lock (Sync) return _lines.ToArray(); }
        }

        static void Add(string level, string message)
        {
            if (Throw) throw new InvalidOperationException("日志替身故意失败");
            lock (Sync) _lines.Add("[" + level + "] " + message);
        }

        public static void Debug(string message) => Add("Debug", message);
        public static void Info(string message) => Add("Info", message);
        public static void Warning(string message) => Add("Warning", message);
        public static void Error(string message) => Add("Error", message);
    }
}
