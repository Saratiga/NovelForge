using System;
using UnityEngine;

namespace NovelForge.Runtime.Tests
{
    // Counts warnings holding a text while alive. LogAssert fails a test only on unexpected errors, so it cannot tell one
    // warning from two.
    public sealed class LogCounter : IDisposable
    {
        private readonly string _text;

        public LogCounter(string text)
        {
            _text = text;
            Application.logMessageReceived += OnLog;
        }

        public int Warnings { get; private set; }

        public void Dispose() => Application.logMessageReceived -= OnLog;

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Warning && message.Contains(_text))
                Warnings++;
        }
    }
}
