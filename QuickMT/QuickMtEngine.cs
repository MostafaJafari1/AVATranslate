using System.Runtime.InteropServices;
using System.Text;

namespace AVATranslate;

internal sealed class QuickMtEngine : IDisposable
{
    // All operations on a handle are serialized by the page's translation loop.
    const string Library = "avaquickmt";
    const string Revision = "quickmt-fa-en-742c3a6f";
    static readonly (string Name, long Length)[] Files =
    [
        ("config.json", 223), ("model.bin", 208401549),
        ("source_vocabulary.json", 1159068), ("target_vocabulary.json", 548114),
        ("src.spm.model", 889048), ("tgt.spm.model", 805200)
    ];
    static readonly SemaphoreSlim Extraction = new(1, 1);
    IntPtr handle;

    [DllImport(Library, EntryPoint = "ava_open", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [Out] byte[] error, int size);

    [DllImport(Library, EntryPoint = "ava_translate", CallingConvention = CallingConvention.Cdecl)]
    static extern int Run(IntPtr engine, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, [Out] byte[] output, int size);

    [DllImport(Library, EntryPoint = "ava_close", CallingConvention = CallingConvention.Cdecl)]
    static extern void Close(IntPtr engine);

    static string Read(byte[] data) => Encoding.UTF8.GetString(data.AsSpan().Slice(0, Array.IndexOf(data, (byte)0)));

    QuickMtEngine(string directory)
    {
        var error = new byte[2048];
        handle = Open(directory, error, error.Length);
        if (handle == IntPtr.Zero) throw new InvalidOperationException(Read(error));
    }

    public static async Task<QuickMtEngine> LoadAsync()
    {
        var root = Android.App.Application.Context.NoBackupFilesDir!.AbsolutePath;
        var dir = Path.Combine(root, Revision);
        await Extraction.WaitAsync().ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(dir);
            foreach (var (name, length) in Files)
            {
                var file = Path.Combine(dir, name);
                if (File.Exists(file) && new FileInfo(file).Length == length) continue;
                // The native runtime expects a directory. Only publish complete files.
                var temp = file + ".partial";
                try
                {
                    using var input = await FileSystem.OpenAppPackageFileAsync("QuickMT/" + name).ConfigureAwait(false);
                    using (var output = File.Create(temp))
                    {
                        await input.CopyToAsync(output, 131072).ConfigureAwait(false);
                        if (output.Length != length) throw new InvalidDataException(name);
                    }
                    File.Move(temp, file, true);
                }
                finally { File.Delete(temp); }
            }
        }
        finally { Extraction.Release(); }
        return new QuickMtEngine(dir);
    }

    public string Translate(string text)
    {
        ObjectDisposedException.ThrowIf(handle == IntPtr.Zero, this);
        var buffer = new byte[65536];
        if (Run(handle, text, buffer, buffer.Length) != 0)
            throw new InvalidOperationException(Read(buffer));
        return Read(buffer);
    }

    public void Dispose()
    {
        var old = Interlocked.Exchange(ref handle, IntPtr.Zero);
        if (old != IntPtr.Zero) Close(old);
    }
}
