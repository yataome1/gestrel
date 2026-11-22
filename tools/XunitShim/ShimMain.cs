// Entry point compiled into test projects only when UseXunitShim=true.
internal static class XunitShimProgram
{
    public static int Main(string[] args) => Xunit.Shim.Runner.Run(typeof(XunitShimProgram).Assembly, args);
}
