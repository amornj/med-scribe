using System.IO;
namespace MedScribe {
    internal static class IconTool {
        private static void Main(string[] args) { using (var icon = Theme.MakeIcon()) using (var file = File.Create(args[0])) icon.Save(file); }
    }
}
