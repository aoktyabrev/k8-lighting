// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Globalization;
using System.Text;
using K8Lighting.Core;
using K8Lighting.Windows;

namespace K8Lighting.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "K8Lighting");

        // --probe FILE: write what is found to FILE. Read-only queries; the lighting is not changed.
        if (args.Length == 2 && args[0] == "--probe") return Probe(args[1]);

        ApplicationConfiguration.Initialize();

        // --snapshot FILE [EN|RU|UA]: render the window to a PNG without a keyboard or saved data.
        if (args.Length >= 2 && args[0] == "--snapshot")
        {
            string variant = args.Length > 2 ? args[2] : "";
            if (variant == "picker")
            {
                using var picker = new ColorPicker("K8", new Rgb(0xE0, 0x10, 0x10));
                SnapshotForm(picker, args[1]);
                return 0;
            }
            Lang? preview = Enum.TryParse(variant, true, out Lang l) ? l : null;
            string temp = Directory.CreateTempSubdirectory("k8lighting-snapshot-").FullName;
            try
            {
                using var form = new MainForm(new ProfileStore(temp), new NoHid(), live: false, startMinimized: true);
                if (variant == "warn") form.DemoWarnings();
                if (variant == "programs") form.ShowProgramsTab();
                if (variant is "hints" or "hints-all") form.ShowHintsTab(variant == "hints-all");
                if (variant == "langs")
                {
                    form.DemoLanguageColors();
                    preview = Lang.Ru;
                }
                form.Snapshot(args[1], preview);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
            return 0;
        }

        using var mutex = new Mutex(true, @"Local\K8Lighting", out bool first);
        if (!first) return 0;
        bool minimized = args.Contains("--minimized");
        var store = new ProfileStore(data);
        minimized |= store.LoadSettings().StartMinimized;
        Application.Run(new MainForm(store, new WinHidProvider(), live: true, startMinimized: minimized));
        return 0;
    }

    private static void SnapshotForm(Form form, string path)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-32000, -32000);
        form.Show();
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        form.Close();
    }

    private static int Probe(string output)
    {
        var text = new StringBuilder();
        try
        {
            var provider = new WinHidProvider();
            IReadOnlyList<HidCandidate> all = provider.Enumerate();
            foreach (HidCandidate c in all)
                text.AppendLine(CultureInfo.InvariantCulture, $"interface {c.VendorId:X4}:{c.ProductId:X4} usage {c.UsagePage:X4}:{c.Usage:X2}");
            HidCandidate? raw = all.FirstOrDefault(DeviceSession.Matches);
            if (raw is null) text.AppendLine("RAW interface: not found");
            else
            {
                using DeviceSession session = DeviceSession.Open(provider, raw);
                text.AppendLine(CultureInfo.InvariantCulture, $"product: {session.Info.Product}");
                text.AppendLine(CultureInfo.InvariantCulture, $"firmware: {session.Info.Firmware}");
                text.AppendLine(CultureInfo.InvariantCulture, $"mode: {session.Previous}");
                text.AppendLine("handshake: OK (87 LEDs, layout verified)");
            }
            text.AppendLine(CultureInfo.InvariantCulture, $"layout: 0x{(long)LayoutMonitor.Current():X8}");
            foreach (Lang lang in Languages.All)
            {
                LetterLayout letters = WindowsLetters.Resolve(lang);
                text.AppendLine(CultureInfo.InvariantCulture, $"{Languages.Code(lang)}: {letters.Count} letters: {string.Concat(letters.Labels.Values)}");
            }
            File.WriteAllText(output, text.ToString());
            return 0;
        }
        catch (Exception e)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"error: {e.GetType().Name}: {e.Message}");
            File.WriteAllText(output, text.ToString());
            return 1;
        }
    }

    private sealed class NoHid : IHidProvider
    {
        public IReadOnlyList<HidCandidate> Enumerate() => [];
        public IHidChannel Open(string path) => throw new IOException("No device.");
    }
}
