using System.Reflection;
using Sekai.SUS;

// Run the real CLI entry point repeatedly without paying process startup per
// chart. Each manifest row is INPUT<TAB>OPTION<TAB>VALUE...; stdout is a protocol.
var entry = typeof(Converter).Assembly.GetType("Program")!
    .GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic)!;
var stdout = Console.Out;
var stderr = Console.Error;
foreach (string line in File.ReadLines(args[0]))
{
    using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
    using var errors = new StringWriter();
    Console.SetOut(output);
    Console.SetError(errors);
    int code;
    try { code = (int)entry.Invoke(null, new object[] { line.Split('\t') })!; }
    finally { Console.SetOut(stdout); Console.SetError(stderr); }
    stdout.WriteLine(code == 0 ? "OK\t" + output.ToString()
        : "ERROR\t" + errors.ToString().Replace('\r', ' ').Replace('\n', ' '));
    stdout.Flush();
}
