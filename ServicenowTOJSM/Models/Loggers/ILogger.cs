using System;

namespace Models.Loggers
{
    public interface ILogger
    {
        void LogException(Exception ex, params object[] args);
        void LogMethod(string message);
    }
}
