using Ciallo.Diagnostics;

namespace Ciallo.Tests;

public sealed class DiagnosticReportTests
{
    [Fact]
    public void CopyingPreviousCrashAfterRestartDoesNotExposeRawLogContents()
    {
        var dir = Directory.CreateTempSubdirectory();
        string current = Guid.NewGuid().ToString("N"), previous = Guid.NewGuid().ToString("N");
        var priorFile = Path.Combine(dir.FullName, "ciallo-20261123.clef");
        var currentFile = Path.Combine(dir.FullName, "ciallo-20261124.clef");
        try
        {
            File.WriteAllText(priorFile, $$"""
                {"Session":"{{previous}}","Lifecycle":"Start"}
                {"Session":"{{previous}}","Lifecycle":"Crash","@x":"private document path","RecentEvents":"private text"}
                """);
            File.WriteAllText(currentFile, $$"""
                {"Session":"{{current}}","Lifecycle":"Start"}
                {"Lifecycle":
                """);
            Assert.Equal($"{previous}: crashed", SessionReport.Previous(dir.FullName, current));
        }
        finally { File.Delete(currentFile); File.Delete(priorFile); dir.Delete(); }
    }
}
