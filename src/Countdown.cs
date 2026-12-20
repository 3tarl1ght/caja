namespace Caja.Local;

public sealed record Countdown(string Id, string Title, DateTimeOffset Created, DateTimeOffset Target)
{
    public const string Bucket = "countdowns";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Title) &&
        Title.Length <= 80 && Created != default && Target > Created;
    public TimeSpan Remaining(DateTimeOffset now) =>
        now >= Target ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Ceiling((Target - now).TotalSeconds));
    public double Elapsed(DateTimeOffset now) =>
        Math.Clamp((now - Created).TotalSeconds / (Target - Created).TotalSeconds, 0, 1);
}
