using System.Text;
using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<string> CheckFormalSources(string root)
    {
        var results = new List<string>();
        try
        {
            CheckPopupAndRouterSources(root, results);
            CheckModMainSources(root, results);
            CheckOtherModuleSources(root, results);
        }
        catch (Exception ex)
        {
            results.Add("失败：源码检查异常：" + ex.GetType().Name + ": " + ex.Message);
        }
        return results;
    }

    static void Pass(List<string> results, string message) => results.Add("通过：" + message);
    static void Fail(List<string> results, string message) => results.Add("失败：" + message);
}