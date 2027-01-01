using System.Security.Principal;
using System.Xml.Linq;
using Xunit;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Backup.Core.Operations;

namespace ImoutoRebirth.Backup.Tests;

public class SchedulerTests
{
    [Theory]
    [InlineData("00:01", "06:01", true)]
    [InlineData("00:01", "06:02", false)]
    public void ComparesRegisteredTriggerWithSchedulerDefaults(string start, string actual, bool matches)
    {
        if (!OperatingSystem.IsWindows())
            return;

        // arrange
        var expected = XDocument.Parse($"""
            <Task><Triggers><TimeTrigger>
              <Repetition><Interval>PT6H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>
              <StartBoundary>2026-12-08T{start}:00</StartBoundary>
              <Enabled>true</Enabled>
            </TimeTrigger></Triggers></Task>
            """);

        var registered = XDocument.Parse($"""
            <Task><Triggers><TimeTrigger>
              <StartBoundary>2026-12-08T{actual}:00</StartBoundary>
              <Repetition><Interval>PT6H</Interval></Repetition>
            </TimeTrigger></Triggers></Task>
            """);

        // act
        Assert.Equal(matches, ScheduledBackup.TriggersMatch(registered, expected));

        registered.Descendants("TimeTrigger").Single().Add(new XElement("Enabled", false));

        // assert
        Assert.False(ScheduledBackup.TriggersMatch(registered, expected));
    }

    [Theory]
    [InlineData("Daily", "ScheduleByDay")]
    [InlineData("Hourly", "Repetition")]
    [InlineData("Weekly", "ScheduleByWeek")]
    public void BuildsWindowsDefinitionWithoutRegistration(string frequency, string expected)
    {
        if (!OperatingSystem.IsWindows())
            return;

        // arrange
        var settings = new BackupSettings { Schedule = new Schedule(frequency, Days: [DayOfWeek.Tuesday]) };
        var owner = WindowsIdentity.GetCurrent().User!.Value;

        // act
        dynamic definition = ScheduledBackup.CreateDefinition(@"C:\Program Files\Imouto\Backup\Config", settings, owner);
        var xml = XDocument.Parse((string)definition.XmlText);

        // assert
        Assert.Contains(xml.Descendants(), x => x.Name.LocalName == expected);
        Assert.Contains(xml.Descendants(), x => x.Name.LocalName == "StartWhenAvailable" && x.Value == "true");
        Assert.Contains(xml.Descendants(), x => x.Name.LocalName == "LogonType" && x.Value == "InteractiveToken");
        Assert.Contains(xml.Descendants(), x => x.Name.LocalName == "Command" && x.Value.EndsWith("ImoutoRebirth.Backup.exe"));
    }
}
