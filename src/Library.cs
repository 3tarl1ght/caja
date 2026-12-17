namespace Caja.Local;

public sealed record ReportSource(
    string Id, string Kind, DateOnly Start, DateOnly End, int Version, string Body);

public sealed record ReportEntry(
    string Id, string Kind, DateOnly Start, DateOnly End, int Version, string Body, bool Archived,
    DateTimeOffset Saved, string TimeZone, string Method, ReportSource[] Sources);

public sealed record TransferEntry(
    string Id, string Body, byte[]? Image, DateTimeOffset Created, DateTimeOffset Expires);
public sealed record TransferPreferences(int Hours);

public sealed record FavoriteEntry(
    string Id, string Title, string Body, string Category, string Source,
    DateTimeOffset Created, DateTimeOffset Updated);

