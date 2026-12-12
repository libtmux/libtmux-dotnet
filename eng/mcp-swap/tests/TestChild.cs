using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace LibTmux.McpSwap.Tests;

internal static partial class TestChild
{
    internal static string Executable => Path.ChangeExtension(typeof(TestChild).Assembly.Location, null);

    internal static Process StartLockClient(string path) =>
        Process.Start(new ProcessStartInfo(Executable)
        {
            ArgumentList = { "--swap-lock-client", path },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        }) ?? throw new IOException("Could not start the record-lock client.");

    // Dispatch before xUnit starts so the child owns its standard streams.
    [ModuleInitializer]
    internal static void Run()
    {
        switch (Environment.GetCommandLineArgs())
        {
            case [_, "--swap-lock-client", string path]:
                TryRecordLock(path);
                break;
            case [_, "--swap-quiet-server", string port]:
                RunServer(port);
                break;
            case [_, "--swap-receipt", string port, string parent]:
                SendReceipt(port, parent);
                break;
            default:
                return;
        }

        Environment.Exit(0);
    }

    private static void TryRecordLock(string path)
    {
        const int TryLock = 2; // F_TLOCK
        using SafeFileHandle file = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        if (LockFile(file, TryLock, 0) == 0)
        {
            Console.WriteLine("acquired");
            Console.ReadLine();
            return;
        }

        int error = Marshal.GetLastPInvokeError();
        int again = OperatingSystem.IsMacOS() ? 35 : 11;
        if (error != again && error != 13) // EAGAIN or EACCES
        {
            throw new IOException(Marshal.GetPInvokeErrorMessage(error));
        }

        Console.WriteLine("blocked");
    }

    [LibraryImport("libc", EntryPoint = "lockf", SetLastError = true)]
    private static partial int LockFile(SafeFileHandle descriptor, int function, long length);

    private static void RunServer(string port)
    {
        using JsonDocument request = JsonDocument.Parse(Console.ReadLine() ?? throw new EndOfStreamException());
        if (request.RootElement.GetProperty("method").GetString() != "initialize")
        {
            throw new InvalidDataException("Expected initialize.");
        }

        using Process child = Process.Start(new ProcessStartInfo(Executable)
        {
            ArgumentList = { "--swap-receipt", port, Environment.ProcessId.ToString(CultureInfo.InvariantCulture) },
            UseShellExecute = false,
        }) ?? throw new IOException("Could not start the receipt process.");
        child.WaitForExit();
    }

    private static void SendReceipt(string port, string parent)
    {
        using TcpClient receipt = new() { ReceiveTimeout = 30_000 };
        receipt.Connect(IPAddress.Loopback, int.Parse(port, CultureInfo.InvariantCulture));
        using NetworkStream stream = receipt.GetStream();
        using StreamWriter writer = new(stream) { AutoFlush = true };
        writer.WriteLine(FormattableString.Invariant($"{parent} {Environment.ProcessId}"));
        stream.ReadByte();
    }
}
