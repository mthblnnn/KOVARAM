using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Kovaram.Ui;

namespace Kovaram;

internal enum InstanceDecision
{
    Start,
    ShowExisting,
}

/// <summary>
/// Échange entre instances de KOVARAM. Une version plus récente peut demander à
/// l’ancienne de se fermer au lieu de simplement réafficher sa fenêtre, ce qui
/// expliquait le retour apparent à une ancienne version quel que soit l’exécutable lancé.
/// </summary>
internal static class InstanceBroker
{
    private const string PipeName = "KOVARAM.Dashboard.v3";

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    internal static void Trace(string message)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LocalFolder);
            string path = Path.Combine(AppPaths.LocalFolder, "instance.log");
            if (File.Exists(path) && new FileInfo(path).Length > 32768)
                File.WriteAllLines(path, File.ReadLines(path).TakeLast(80).ToArray());
            File.AppendAllText(path,
                $"{DateTime.Now:HH:mm:ss.fff} [{Environment.ProcessId}] {message}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // diagnostic facultatif
        }
    }

    public static InstanceDecision Ask(Version current)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(500);
            Trace("client : connecté");
            WriteLine(pipe, $"HELLO {current} {Environment.ProcessId}");
            string? reply = ReadLineAsync(pipe, TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            Trace($"réponse du serveur : {reply ?? "(vide)"}");
            if (reply is not null && reply.StartsWith("VERSION ", StringComparison.Ordinal) &&
                Version.TryParse(reply[8..], out var running))
            {
                if (running >= current)
                {
                    WriteLine(pipe, "SHOW");
                    return InstanceDecision.ShowExisting;
                }
                WriteLine(pipe, "CLOSE");
                return InstanceDecision.Start;
            }
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException
                                       or InvalidOperationException or ObjectDisposedException
                                       or OperationCanceledException)
        {
            Trace("canal indisponible : " + ex.GetType().Name + " " + ex.Message);
            // instance ancienne ou déjà fermée : le repli ci-dessous s’en occupe
        }
        return AskLegacy(current);
    }

    /// <summary>Repli pour les versions antérieures, qui ne connaissent pas le canal nommé.</summary>
    private static InstanceDecision AskLegacy(Version current)
    {
        foreach (var process in Process.GetProcessesByName("Kovaram"))
        {
            try
            {
                if (process.Id == Environment.ProcessId)
                    continue;
                IntPtr window = process.MainWindowHandle;
                if (window == IntPtr.Zero)
                    continue; // plugin de la zone de notification, sans fenêtre principale
                string path = process.MainModule?.FileName ?? "";
                Version running = AppInfo.FromFile(path);
                if (running != new Version(0, 0, 0, 0) && running < current)
                {
                    Trace($"repli : fermeture de l’ancienne instance {AppInfo.Text(running)}");
                    PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    return InstanceDecision.Start;
                }

                // Même version, version plus récente ou illisible : on réaffiche l’instance.
                Trace($"repli : réaffichage de l’instance {AppInfo.Text(running)}");
                PostMessage(new IntPtr(0xFFFF), MainForm.ShowMessageId, IntPtr.Zero, IntPtr.Zero);
                return InstanceDecision.ShowExisting;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // processus protégé ou terminé entre-temps
            }
            finally
            {
                process.Dispose();
            }
        }
        return InstanceDecision.Start;
    }

    public static void Listen(Form form)
    {
        _ = Task.Run(() => ServeAsync(form));
    }

    private static async Task ServeAsync(Form form)
    {
        Trace("serveur démarré");
        while (!form.IsDisposed)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                string? hello = await ReadLineAsync(pipe, TimeSpan.FromSeconds(3));
                if (hello is null)
                    continue;
                Trace("serveur : " + hello);
                await WriteLineAsync(pipe, $"VERSION {AppInfo.Current}");
                string? command = await ReadLineAsync(pipe, TimeSpan.FromSeconds(3));
                Trace("serveur : commande " + (command ?? "(vide)"));
                if (command == "SHOW")
                    form.BeginInvoke(() => Activate(form));
                else if (command == "CLOSE")
                    form.BeginInvoke(form.Close);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException
                                           or InvalidOperationException or TimeoutException or OperationCanceledException)
            {
                if (form.IsDisposed)
                    return;
                Trace("serveur : " + ex.GetType().Name + " " + ex.Message);
                await Task.Delay(300);
            }
        }
    }

    private static void Activate(Form form)
    {
        if (form.WindowState == FormWindowState.Minimized)
            form.WindowState = FormWindowState.Normal;
        form.Activate();
    }

    private static void WriteLine(PipeStream pipe, string line)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        pipe.Write(bytes, 0, bytes.Length);
        pipe.Flush();
    }

    private static async Task WriteLineAsync(PipeStream pipe, string line)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        await pipe.WriteAsync(bytes);
        await pipe.FlushAsync();
    }

    /// <summary>Lit une ligne complète avec une échéance, sans dépendre du buffering de StreamReader.</summary>
    private static async Task<string?> ReadLineAsync(PipeStream pipe, TimeSpan timeout)
    {
        var buffer = new byte[256];
        var text = new StringBuilder();
        using var cancellation = new CancellationTokenSource(timeout);
        while (true)
        {
            int read = await pipe.ReadAsync(buffer, cancellation.Token);
            if (read <= 0)
                return text.Length == 0 ? null : text.ToString();
            for (int index = 0; index < read; index++)
            {
                if (buffer[index] == (byte)'\n')
                    return text.ToString().TrimEnd('\r');
                text.Append((char)buffer[index]);
            }
            if (text.Length > 1024)
                return text.ToString();
        }
    }
}
