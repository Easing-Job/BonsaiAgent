namespace BonsaiAgent.Tools;

internal static class WorkspaceEnumeration
{
    public static IEnumerable<string> Walk(string root, bool includeDirs)
    {
        var ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".git", "bin", "obj", "node_modules", ".vs", ".venv" };

        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            IEnumerable<string> subdirs;
            try { subdirs = Directory.EnumerateDirectories(current); } catch { continue; }
            foreach (var dir in subdirs)
            {
                if (ignored.Contains(Path.GetFileName(dir))) continue;
                if (includeDirs) yield return dir;
                stack.Push(dir);
            }

            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(current); } catch { continue; }
            foreach (var file in files) yield return file;
        }
    }
}
