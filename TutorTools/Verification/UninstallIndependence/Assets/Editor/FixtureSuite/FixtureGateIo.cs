using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace IndependenceFixtureEditor
{
    internal static class FixtureGateIo
    {
        public static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == name) return args[i + 1];
            return "";
        }

        public static void WriteJson(string file, object value)
        {
            string full = Path.GetFullPath(file);
            string directory = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(full, JsonUtility.ToJson(value, true) + "\n", new UTF8Encoding(false));
        }

        public static string Vec(Vector3 value)
        {
            return string.Format(CultureInfo.InvariantCulture, "({0:0.###},{1:0.###},{2:0.###})", value.x, value.y, value.z);
        }

        public static string ErrorText(Exception error)
        {
            return error.GetType().Name + ": " + error.Message;
        }
    }
}
