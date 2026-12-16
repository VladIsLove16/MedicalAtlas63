using System;
using System.Collections.Generic;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using System.IO;
using System.Net;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Atlas.RemoteControl.Editor
{
    /// <summary>
    /// One-click Windows Unity Editor setup for Watson 8.0.4 and transitive NuGet
    /// dependencies. Restores via the OFFICIAL NuGet CLI; only netstandard
    /// managed DLLs are copied. Source repository contains no borrowed DLLs.
    /// </summary>
    public static class AtlasWatsonInstaller
    {
        private const string WatsonVersion = "8.0.4";
        private const string Define = "ATLAS_WATSON_ENABLED";
        private const string TargetRelative = "Assets/Plugins/MedicalAtlasWatson";
        private const string NugetCliUrl =
            "https://dist.nuget.org/win-x86-commandline/latest/nuget.exe";

        [MenuItem("Tools/Medical Atlas/Remote Control/Install Watson Webserver 8.0.4")]
        public static void Install()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor)
            {
                EditorUtility.DisplayDialog("Medical Atlas",
                    "This installer uses the official Windows NuGet CLI. On other systems, " +
                    "restore Watson 8.0.4 for netstandard2.1 and copy all runtime DLLs " +
                    "into Assets/Plugins/MedicalAtlasWatson.", "OK");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Medical Atlas", "Exit Play Mode first.", "OK");
                return;
            }

            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var work = Path.Combine(root, "Library", "AtlasWatsonNuGet");
            var staging = Path.Combine(work, "restored");
            var tool = Path.Combine(work, "nuget.exe");
            var destination = Path.Combine(Application.dataPath, "Plugins", "MedicalAtlasWatson");
            try
            {
                Directory.CreateDirectory(work);
                if (!File.Exists(tool))
                {
                    EditorUtility.DisplayProgressBar("Medical Atlas", "Downloading official NuGet CLI", 0.1f);
                    // NuGet CLI is a Microsoft-published executable; download only
                    // from dist.nuget.org. The project never executes package hooks.
                    using (var client = new WebClient())
                        client.DownloadFile(NugetCliUrl, tool);
                }
                Directory.CreateDirectory(staging);
                EditorUtility.DisplayProgressBar("Medical Atlas", "Restoring Watson 8.0.4 dependencies", 0.3f);
                var arguments = "install Watson -Version " + WatsonVersion +
                    " -Framework netstandard2.1 -DependencyVersion Lowest" +
                    " -Source https://api.nuget.org/v3/index.json -NonInteractive" +
                    " -OutputDirectory \"" + staging + "\"";
                var start = new ProcessStartInfo(tool, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = false,
                    WorkingDirectory = work
                };
                using (var process = Process.Start(start))
                {
                    if (process == null) throw new InvalidOperationException("NuGet CLI did not start.");
                    var output = process.StandardOutput.ReadToEnd();
                    if (!process.WaitForExit(120000) || process.ExitCode != 0)
                    {
                        if (!process.HasExited) process.Kill();
                        throw new InvalidOperationException("NuGet restore failed (see Editor log). " +
                            "Check network access to nuget.org.");
                    }
                    // No output dump: avoid logging arbitrary package metadata.
                    if (string.IsNullOrEmpty(output))
                        Debug.LogWarning("Watson NuGet produced no textual summary.");
                }

                var all = Directory.GetDirectories(staging, "*", SearchOption.TopDirectoryOnly);
                if (all.Length < 2)
                    throw new InvalidOperationException("Watson dependencies were not restored.");
                // Resolve before touching any existing Assets.
                var binaries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var package in all)
                {
                    var lib = Path.Combine(package, "lib");
                    if (!Directory.Exists(lib)) continue;
                    string chosen = null;
                    foreach (var tfm in new[] {
                        "netstandard2.1", "netstandard2.0", "netstandard1.6",
                        "netstandard1.5", "netstandard1.4", "netstandard1.3", "netstandard1.2"
                    })
                    {
                        var folder = Path.Combine(lib, tfm);
                        if (!Directory.Exists(folder)) continue;
                        chosen = folder;
                        break;
                    }
                    if (chosen == null) continue;
                    foreach (var dll in Directory.GetFiles(chosen, "*.dll"))
                    {
                        var name = Path.GetFileName(dll);
                        if (binaries.ContainsKey(name))
                            throw new InvalidOperationException("Duplicate dependency DLL: " + name);
                        binaries.Add(name, dll);
                    }
                }
                if (!binaries.ContainsKey("WatsonWebserver.dll"))
                    throw new InvalidOperationException(
                        "WatsonWebserver.dll netstandard2.1 was not restored.");
                Directory.CreateDirectory(destination);
                EditorUtility.DisplayProgressBar("Medical Atlas", "Importing managed assemblies", 0.85f);
                foreach (var pair in binaries)
                {
                    var target = Path.Combine(destination, pair.Key);
                    // Never silently replace a manually installed assembly.
                    if (File.Exists(target) && !EqualFiles(pair.Value, target))
                        throw new InvalidOperationException("Existing DLL differs: " + pair.Key +
                            ". Review and remove the old dependency manually.");
                    if (!File.Exists(target)) File.Copy(pair.Value, target);
                }
                var notice = new StringBuilder();
                notice.AppendLine("# Watson Webserver - NuGet managed dependencies");
                notice.AppendLine();
                notice.AppendLine("Watson NuGet version: " + WatsonVersion +
                    " (netstandard2.1), restored by official nuget.exe.");
                notice.AppendLine("Source: https://www.nuget.org/packages/Watson/" + WatsonVersion);
                notice.AppendLine("The DLLs and dependencies are third-party software. " +
                    "Review individual package licenses before distribution.");
                notice.AppendLine("Original DLLs are installed into this directory by Unity Editor, " +
                    "not bundled in Git.");
                notice.AppendLine("Restored package directories:");
                Array.Sort(all, StringComparer.OrdinalIgnoreCase);
                foreach (var folder in all) notice.AppendLine("- " + Path.GetFileName(folder));
                File.WriteAllText(Path.Combine(destination, "WATSON_PACKAGES.md"), notice.ToString());

                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var targetPlatform = NamedBuildTarget.Standalone;
                var defines = new List<string>(PlayerSettings
                    .GetScriptingDefineSymbols(targetPlatform)
                    .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                if (!defines.Contains(Define))
                {
                    defines.Add(Define);
                    PlayerSettings.SetScriptingDefineSymbols(targetPlatform,
                        string.Join(";", defines));
                }
                Debug.Log("Medical Atlas: installed Watson Webserver " + WatsonVersion +
                    " with " + binaries.Count +
                    " managed assemblies. Unity will recompile scripts. " +
                    "Check Console, then start the RemoteControl scene.");
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Watson imported. Unity will recompile. Check Console for errors. " +
                    "If a dependency conflicts, report its assembly name before testing.", "OK");
            }
            catch (Exception ex)
            {
                Debug.LogError("Medical Atlas Watson install failed: " +
                    ex.GetType().Name + ": " + ex.Message);
                EditorUtility.DisplayDialog("Medical Atlas",
                    "Watson install did not complete. Inspect the Unity Console. " +
                    "No installed version is assumed working.", "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static bool EqualFiles(string first, string second)
        {
            var a = new FileInfo(first);
            var b = new FileInfo(second);
            if (a.Length != b.Length) return false;
            using (var streamA = File.OpenRead(first))
            using (var streamB = File.OpenRead(second))
            {
                int left, right;
                do
                {
                    left = streamA.ReadByte();
                    right = streamB.ReadByte();
                    if (left != right) return false;
                } while (left >= 0);
                return true;
            }
        }
    }
}
