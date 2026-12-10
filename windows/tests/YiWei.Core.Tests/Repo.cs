namespace YiWei.Core.Tests;

/// <summary>Files of the Android app this Windows code must stay in step with.</summary>
internal static class Repo
{
    public static string Root { get; } = Find();

    private static string Find()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "src", "js", "00-head-config.js"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    public static string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Root }.Concat(parts).ToArray()));
    public static string JavaDir => Path.Combine(Root, "app", "src", "main", "java", "com", "google", "android", "youtube", "pro");
    public static string Java(string rel) => File.ReadAllText(Path.Combine(JavaDir, rel));
}
