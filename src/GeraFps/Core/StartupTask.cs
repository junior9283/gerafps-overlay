using System.Diagnostics;
using System.Security;

namespace GeraFps.Core;

/// <summary>
/// Inicialização com o Windows via Agendador de Tarefas: apps que exigem administrador não iniciam
/// pela chave Run do registro. A tarefa roda no logon com privilégio máximo e também na bateria.
/// </summary>
public static class StartupTask
{
    public const string TaskName = "GeraFPS Overlay";

    public static bool Set(bool enable, string exePath)
    {
        if (!enable) return Run($"/Delete /F /TN \"{TaskName}\"") || !Exists();

        var user = SecurityElement.Escape($"{Environment.UserDomainName}\\{Environment.UserName}");
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exePath)}</Command><Arguments>--tray</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), $"gerafps_task_{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
            return Run($"/Create /F /TN \"{TaskName}\" /XML \"{file}\"");
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static bool Exists() => Run($"/Query /TN \"{TaskName}\"");

    private static bool Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        p.WaitForExit(15_000);
        return p.ExitCode == 0;
    }
}
