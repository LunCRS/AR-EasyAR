using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace CityBuilder
{
    public sealed class CityDebugLog
    {
        private readonly Queue<string> entries = new Queue<string>();
        private readonly object gate = new object();
        private readonly int capacity;
        public CityDebugLog(int capacity = 100) { this.capacity = Math.Max(1, capacity); }
        public void Add(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (message.Length > 2200) message = message.Substring(0, 2200) + "…";
            lock (gate)
            {
                while (entries.Count >= capacity) entries.Dequeue();
                entries.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff") + " " + message);
            }
        }
        public void Capture(string message, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            Add("[" + type + "] " + message +
                (type == LogType.Exception || type == LogType.Error || type == LogType.Assert ? "\n" + stack : ""));
        }
        public string Read()
        {
            lock (gate)
            {
                var builder = new StringBuilder();
                foreach (var entry in entries) builder.AppendLine(entry);
                return builder.Length == 0 ? "暂无告警或状态变更记录" : builder.ToString();
            }
        }
        public void Clear() { lock (gate) entries.Clear(); }
    }
}
