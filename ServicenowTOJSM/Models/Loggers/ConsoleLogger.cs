using System;

namespace Models.Loggers
{
    public class ConsoleLogger : ILogger
    {
        public void LogException(Exception ex, params object[] args)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[ERROR] {ex.Message}");
            if (ex.StackTrace != null)
                Console.WriteLine(ex.StackTrace);
            Console.ResetColor();
        }

        public void LogMethod(string message)
        {
            Console.WriteLine(message);
        }
    }
}
