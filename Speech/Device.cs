using System.Runtime.InteropServices;
using System.Text;

namespace WhisperStudio.Speech;

public record Device(string Name, int? Index)
{
    public bool IsGpu => Index.HasValue;
    public override string ToString() => Name;

    public static IReadOnlyList<Device> Available { get; } = Enumerate();

    private static QueryMemory? memory;
    private delegate void QueryMemory(int index, out nuint free, out nuint total);
    public (long Free, long Total) VideoMemory()
    {
        if (Index is not int id || memory == null) return default;
        memory(id, out var free, out var total);
        return ((long)free, (long)total);
    }

    private delegate int CountDevices();
    private delegate void DescribeDevice(int index, [Out] byte[] name, nuint length);

    // Query ggml itself so the indices agree with both native engines on hybrid laptops.
    private static IReadOnlyList<Device> Enumerate()
    {
        List<Device> devices = [];
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "runtimes", "vulkan", "win-x64", "ggml-vulkan-whisper.dll");
            var handle = NativeLibrary.Load(path, typeof(Device).Assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
            if (NativeLibrary.TryGetExport(handle, "ggml_backend_vk_get_device_memory", out var address))
                memory = Marshal.GetDelegateForFunctionPointer<QueryMemory>(address);
            var count = Marshal.GetDelegateForFunctionPointer<CountDevices>(
                NativeLibrary.GetExport(handle, "ggml_backend_vk_get_device_count"))();
            var describe = Marshal.GetDelegateForFunctionPointer<DescribeDevice>(
                NativeLibrary.GetExport(handle, "ggml_backend_vk_get_device_description"));
            for (int i = 0; i < count; i++)
            {
                var name = new byte[512];
                describe(i, name, (nuint)name.Length);
                devices.Add(new Device(Encoding.UTF8.GetString(name).TrimEnd('\0'), i));
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // The CPU runtime also works without a Vulkan driver.
        }
        return [.. devices.OrderByDescending(d => d.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)), new("CPU", null)];
    }
}
