// Pure combat rules may not encounter any runtime logging failures.
namespace WkAccess.A11y;

internal static class A11yLog
{
    internal static void Warning(string message) => throw new InvalidOperationException(message);
}
