using System.Globalization;

namespace OpcUa.Bench.Host.Signals;

public sealed partial record SignalName
{
    private readonly string fullName;
    private readonly string folder;
    private readonly string baseName;
    private readonly int tagCount;

    public partial string FullName { get => fullName; }
    public partial string Folder { get => folder; }
    public partial string BaseName { get => baseName; }
    public partial int TagCount { get => tagCount; }

    private SignalName(string fullName, string folder, string baseName, int tagCount)
    {
        this.fullName = fullName;
        this.folder = folder;
        this.baseName = baseName;
        this.tagCount = tagCount;
    }

    public static partial SignalName Parse(string fullName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        if (fullName.Any(char.IsWhiteSpace) || fullName.StartsWith('.') || fullName.EndsWith('.')
            || fullName.Contains("..", StringComparison.Ordinal))
            throw new FormatException("Имя сигнала содержит пробелы или пустые части.");

        int separator = fullName.LastIndexOf('.');
        string folder = separator < 0 ? "" : fullName[..separator];
        string label = fullName[(separator + 1)..];
        int bracket = label.LastIndexOf('[');
        if (bracket <= 0 || !label.EndsWith(']'))
            return new SignalName(fullName, folder, label, 1);

        var suffix = label.AsSpan(bracket + 1, label.Length - bracket - 2);
        if (suffix.IsEmpty || suffix[0] == '0' || suffix.ContainsAnyExceptInRange('0', '9'))
            return new SignalName(fullName, folder, label, 1);

        if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
            throw new FormatException("Слишком много тегов в группе.");

        return new SignalName(fullName, folder, label[..bracket], count);
    }

    public override partial string ToString() => FullName;
}
