using System.Reflection;

namespace DMTool.Core
{
    public static class AppInfo
    {
        public const string Name = "DM Tool";
        public const string Author = "Robert Bladowski";
        public const string Website = "https://github.com/Hellboy-2010/DMTool";
        public const string AiNotice = "Mit Hilfe einer KI erstellt (Claude Opus von Anthropic)";
        public static string Version { get; } = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
    }
}
