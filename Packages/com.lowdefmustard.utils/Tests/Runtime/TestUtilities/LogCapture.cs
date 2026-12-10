using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LowDefMustard.Utils.Tests
{
    public sealed class LogCapture : IDisposable
    {
        // State
        private readonly LogType logType;
        private readonly List<string> messages = new();

        public LogCapture(LogType logType)
        {
            this.logType = logType;
            Application.logMessageReceived += Record;
        }

        public IReadOnlyList<string> GetMessages() => messages;
        public List<string> GetMatching(params string[] fragments) => messages.Where(message => fragments.Any(message.Contains)).ToList();
        public void Dispose() => Application.logMessageReceived -= Record;

        private void Record(string message, string stackTrace, LogType receivedType)
        {
            if (receivedType == logType) { messages.Add(message); }
        }
    }
}
