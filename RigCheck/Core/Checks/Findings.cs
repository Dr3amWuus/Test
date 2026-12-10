namespace RigCheck.Core.Checks;

/// <summary>Ok = positive check item (green tick), Info = good to know, Warning = yellow, Critical = red.</summary>
public enum Severity { Ok, Info, Warning, Critical }

/// <summary>One item of the assessment ("Befund").</summary>
public sealed record Finding(Severity Severity, string Category, string Title, string? Detail = null)
{
    public static string Label(Severity s) => s switch
    {
        Severity.Ok => "OK", Severity.Info => "Info", Severity.Warning => "Hinweis", _ => "Kritisch",
    };
}

/// <summary>Traffic light of the whole check.</summary>
public enum Verdict { Green, Yellow, Red, Grey }

public static class Ampel
{
    public static string Key(Verdict v) => v switch { Verdict.Green => "green", Verdict.Yellow => "yellow", Verdict.Red => "red", _ => "grey" };
    public static string Color(Verdict v) => v switch { Verdict.Green => "#1f9d55", Verdict.Yellow => "#c27c0e", Verdict.Red => "#d64545", _ => "#8a8f98" };
}
