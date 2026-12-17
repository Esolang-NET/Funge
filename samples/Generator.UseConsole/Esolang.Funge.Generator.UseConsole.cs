using Esolang.Funge;
using System.Text;

// string return (file-based)
Console.WriteLine($"{nameof(Program.HelloWorld)}: {Program.HelloWorld()}");

// Task<string> return (file-based)
Console.WriteLine($"{nameof(Program.HelloWorldAsync)}: {await Program.HelloWorldAsync()}");

// void with TextWriter output (file-based)
using var textWriter = new StringWriter();
Program.HelloWorldWriter(textWriter);
Console.WriteLine($"{nameof(Program.HelloWorldWriter)}: {textWriter}");

// IEnumerable<byte> (file-based)
Console.WriteLine($"{nameof(Program.HelloWorldBytes)}: {Encoding.UTF8.GetString([.. Program.HelloWorldBytes()])}");

// IAsyncEnumerable<byte> (file-based)
Console.WriteLine($"{nameof(Program.HelloWorldBytesAsync)}: {Encoding.UTF8.GetString(await ToByteArrayAsync(Program.HelloWorldBytesAsync()))}");

// Inline source — same "Hello, World!" program embedded as a string literal
Console.WriteLine($"{nameof(Program.HelloWorldInline)}: {Program.HelloWorldInline()}");

// 3D (Trefunge) — layer Z=0 uses 'l' to jump into layer Z=1 where Hello World runs
Console.WriteLine($"{nameof(Program.HelloWorld3D)}: {Program.HelloWorld3D()}");

static async Task<byte[]> ToByteArrayAsync(IAsyncEnumerable<byte> source)
{
    var list = new List<byte>();
    await foreach (var b in source)
        list.Add(b);
    return [.. list];
}

// The top-level statements above are the entry point; this declaration
// merges with the compiler-generated partial Program class.
static partial class Program
{
    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial string HelloWorld();

    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial Task<string> HelloWorldAsync();

    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial void HelloWorldWriter(TextWriter output);

    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial IEnumerable<byte> HelloWorldBytes();

    [GenerateFungeMethod("Programs/hello.b98")]
    public static partial IAsyncEnumerable<byte> HelloWorldBytesAsync();

    // InlineSource: no .b98 file needed — Funge-98 code is embedded directly
    [GenerateFungeMethod(InlineSource = "64+\"!dlroW ,olleH\">:#,_@")]
    public static partial string HelloWorldInline();

    // 3D (Trefunge): layer Z=0 executes 'l' (go low) to enter layer Z=1 where Hello World runs
    [GenerateFungeMethod("Programs/hello3d.b98")]
    public static partial string HelloWorld3D();
}
