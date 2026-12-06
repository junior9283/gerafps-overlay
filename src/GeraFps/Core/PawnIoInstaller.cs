using System.Diagnostics;
using System.Security.Cryptography;

namespace GeraFps.Core;

/// <summary>
/// O PawnIO é o driver assinado que o LibreHardwareMonitor usa para ler a temperatura da CPU.
/// Ele é freeware de terceiros, então não vai dentro do MSI: é baixado do release oficial,
/// conferido por SHA-256 e instalado em modo silencioso quando o usuário pedir.
/// </summary>
public static class PawnIoInstaller
{
    private const string Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
    private const string Sha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";

    public static bool IsInstalled()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
        return key is not null;
    }

    /// <summary>Baixa, valida e instala. Retorna null em caso de sucesso ou a mensagem de erro.</summary>
    public static async Task<string?> InstallAsync()
    {
        try
        {
            using var temp = new SecureTemp();
            var file = temp.File("PawnIO_setup.exe");
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) })
            {
                var bytes = await http.GetByteArrayAsync(Url);
                if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(Sha256, StringComparison.OrdinalIgnoreCase))
                    return L.T("O arquivo baixado não confere com a assinatura esperada.", "Downloaded file hash mismatch.");
                // Gravado na pasta só de administradores: um processo sem elevação não consegue trocá-lo antes da execução.
                await File.WriteAllBytesAsync(file, bytes);
            }

            using var p = Process.Start(new ProcessStartInfo(file, "-install -silent") { UseShellExecute = false, CreateNoWindow = true })!;
            await p.WaitForExitAsync();
            return p.ExitCode is 0 or 3010 ? null : $"PawnIO setup exit code {p.ExitCode}";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
