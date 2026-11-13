using System;
using System.Collections.Generic;
using System.IO;
namespace JSONConverter
{
    static class Program
    {
        public static readonly string ConfigFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
        public static JSONConverterConfig Config = new JSONConverterConfig();
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
                System.Windows.Forms.Application.Run(new JSONConverterForm());
                return 0;
            }
            var log = new List<string>();
            string logPath = null;
            int exitCode = 0;
            try
            {
                var options = new Dictionary<string, string>();
                if (args.Length % 2 != 0) throw new ArgumentException("Usage: --input file.xlsx --output folder [--log file.txt]");
                for (int i = 0; i < args.Length; i += 2)
                {
                    if (args[i] != "--input" && args[i] != "--output" && args[i] != "--log") throw new ArgumentException("Unknown option " + args[i]);
                    options.Add(args[i], args[i + 1]);
                }
                if (options.ContainsKey("--log")) logPath = options["--log"];
                if (!options.ContainsKey("--input") || !options.ContainsKey("--output"))
                    throw new ArgumentException("Both --input and --output are required.");
                ConverterCore.ConvertFile(options["--input"], options["--output"], log.Add);
                log.Add("SUCCESS");
            }
            catch (Exception e) { log.Add("ERROR: " + e.Message); exitCode = 1; }
            if (logPath != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(logPath)));
                File.WriteAllLines(logPath, log.ToArray(), new System.Text.UTF8Encoding(false));
            }
            foreach (var line in log) Console.WriteLine(line);
            return exitCode;
        }
    }
}
