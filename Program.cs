using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace ArcaneCrashOlvaso
{
    internal static class Program
    {
        private static readonly Dictionary<string, Assembly> Libraries = new Dictionary<string, Assembly>();

        public static readonly string OwnCrashes = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Hogwarts Legacy\ArcaneMP\Saved\Crashes");

        [STAThread]
        private static void Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => LoadLibrary(new AssemblyName(e.Name).Name);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args.Length > 0 ? args : new[] { OwnCrashes }));
        }

        /// <summary>The libraries are embedded in the exe, so that it stays a single file.</summary>
        private static Assembly LoadLibrary(string name)
        {
            lock (Libraries)
            {
                if (Libraries.TryGetValue(name, out Assembly library)) return library;
                using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".dll"))
                {
                    if (resource != null)
                    {
                        var bytes = new MemoryStream();
                        resource.CopyTo(bytes);
                        library = Assembly.Load(bytes.ToArray());
                    }
                    return Libraries[name] = library;
                }
            }
        }
    }
}
