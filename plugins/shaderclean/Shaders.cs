// Quillion plugin: Shader cleaner. Games keep compiled shaders in caches of the graphics driver and of DirectX. After
// a driver update old ones can give stutters. This empties those caches; games build them again (the first minutes
// of a game can stutter a little while that happens). Only while no game runs. Files in use stay.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionShaders
{
    public class ShadersPlugin : Plugin
    {
        /// Name and folder of each cache.
        static List<string[]> Caches()
        {
            string l = Desk.Local, ll = Desk.LocalLow;
            return new List<string[]>
            {
                new[] { "NVIDIA DirectX", Path.Combine(l, "NVIDIA\\DXCache") },
                new[] { "NVIDIA OpenGL", Path.Combine(l, "NVIDIA\\GLCache") },
                new[] { "NVIDIA (per driver)", Path.Combine(ll, "NVIDIA\\PerDriverVersion\\DXCache") },
                new[] { "AMD DirectX", Path.Combine(l, "AMD\\DxCache") },
                new[] { "AMD DirectX 12", Path.Combine(l, "AMD\\DxcCache") },
                new[] { "AMD OpenGL", Path.Combine(l, "AMD\\GLCache") },
                new[] { "AMD Vulkan", Path.Combine(l, "AMD\\VkCache") },
                new[] { "Intel", Path.Combine(ll, "Intel\\ShaderCache") },
                new[] { "DirectX (Windows)", Path.Combine(l, "D3DSCache") },
            };
        }
        StackPanel list; Button go;

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "Shader caches");
            card.Children.Add(Q.Text("Do this after a driver update, or when a game that ran fine starts to stutter. Games build their shaders again, so the first minutes of each game can stutter a little.", "Small", 2));
            list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; card.Children.Add(list);
            go = Q.Button("Clear them", "Primary", b => Run()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(go);
            Measure();
        }

        void Measure()
        {
            list.Children.Clear(); list.Children.Add(Q.Text("Measuring...", "Small"));
            var caches = Caches();
            System.Threading.Tasks.Task.Run(() => caches.Where(c => Directory.Exists(c[1])).Select(c => new KeyValuePair<string, long>(c[0], Desk.Size(c[1]))).ToList())
                .ContinueWith(t => Q.UI(() =>
                {
                    list.Children.Clear(); if (t.IsFaulted) return;
                    foreach (var c in t.Result) list.Children.Add(Q.Row(Q.TwoSides(Q.Text(c.Key, "Small"), Q.Text(Desk.MB(c.Value), "Small"))));
                    list.Children.Add(Q.Row(Q.TwoSides(Q.Text("Together", "CardTitle"), Q.Text(Desk.MB(t.Result.Sum(c => c.Value)), "CardTitle"))));
                }));
        }

        void Run()
        {
            if (Q.Testing) return;
            if (Q.Game != null) { Q.Ask("Close " + Q.Game + " first: a game uses these files while it runs."); return; }
            go.IsEnabled = false; Q.Busy(1); var caches = Caches();
            System.Threading.Tasks.Task.Run(() => caches.Sum(c => Desk.Empty(c[1]))).ContinueWith(t => Q.UI(() =>
            {
                Q.Busy(-1); go.IsEnabled = true;
                if (!t.IsFaulted) Q.Log("Shader caches: " + Desk.MB(t.Result) + " cleared. Files in use stayed.", "ok");
                Measure();
            }));
        }

        public override void Test(Action<string, bool> ok)
        {
            ok("shaderclean: every cache is in your own folders", Caches().All(c => c[1].StartsWith(Path.GetDirectoryName(Desk.Local), StringComparison.OrdinalIgnoreCase)));
            string root = Path.Combine(Path.GetTempPath(), "qtest-shader-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "a")); File.WriteAllBytes(Path.Combine(root, "a\\s.bin"), new byte[400]); File.WriteAllBytes(Path.Combine(root, "t.toc"), new byte[100]);
                ok("shaderclean: measures", Desk.Size(root) == 500);
                ok("shaderclean: clears, the folder stays", Desk.Empty(root) == 500 && Directory.Exists(root) && Desk.Size(root) == 0);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }
}
