using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace CrimsonEye {
// Alan adları settings.ini anahtarlarıdır; değiştirilirse eski ayarlar okunmaz.
public class Settings {
    public int Mode = 0, Theme = 0, Density = 100, Scale = 100, Speed = 65, Glitch = 70, Stage = 0;
    public bool Tears = true, Scar = true, Squint = true, Noise = true;
    public bool Music = true;
    public int MusicPower = 75, MusicSensitivity = 100, MusicStyle = 1;
    public bool SpotifyPanel = true;
    public int SpotifySize = 100;
    public int Power = 1;
    public bool DesktopClick = true;
    public bool LightPupil = true;
    public bool Touch = true;
    public bool DarkSleep = true;
    public bool CursorFollow = true, Restless = true, Stares = true;
    public bool Wander = true, Sleep = true, Clock = false, SongProgress = true, OtherPlayers = false;
    public int SleepMinutes = 3;
    public bool AutoStart = true;
    public bool Emotions = true, Notices = true, Saver = true;
    public int SaverMinutes = 5;

    static string PathName { get { return Path.Combine(Program.DataDir, "settings.ini"); } }

    static readonly Dictionary<string, int[]> Limits = new Dictionary<string, int[]> {
        {"Mode", new[]{0,EyeState.StageCount}}, {"Theme", new[]{0,5}}, {"Density", new[]{60,160}}, {"Scale", new[]{60,140}},
        {"Speed", new[]{10,100}}, {"Glitch", new[]{0,100}}, {"Stage", new[]{0,EyeState.StageCount - 1}}, {"MusicPower", new[]{0,100}},
        {"MusicSensitivity", new[]{25,200}}, {"MusicStyle", new[]{0,2}}, {"SpotifySize", new[]{80,120}}, {"Power", new[]{0,2}}, {"SleepMinutes", new[]{1,30}}, {"SaverMinutes", new[]{1,60}}
    };

    public void Save() {
        var text = new StringBuilder();
        foreach (FieldInfo field in GetType().GetFields())
            text.AppendLine(field.Name + "=" + Convert.ToString(field.GetValue(this), CultureInfo.InvariantCulture));
        try {
            string temp = PathName + ".tmp";
            File.WriteAllText(temp, text.ToString());
            if (File.Exists(PathName)) File.Replace(temp, PathName, null); else File.Move(temp, PathName);
        } catch (Exception e) { Program.Log("Ayarlar kaydedilemedi: " + e.Message); }
    }

    public static Settings Load() {
        var settings = new Settings();
        string[] lines;
        try { lines = File.ReadAllLines(PathName); } catch (IOException) { return settings; } catch (UnauthorizedAccessException) { return settings; }
        settings.Read(lines);
        return settings;
    }

    public void Read(IEnumerable<string> lines) {
        foreach (string line in lines) {
            string[] pair = line.Split('=');
            FieldInfo field = pair.Length == 2 ? GetType().GetField(pair[0]) : null;
            if (field == null) continue;
            bool flag; int number;
            if (field.FieldType == typeof(bool)) { if (bool.TryParse(pair[1], out flag)) field.SetValue(this, flag); }
            else if (int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) {
                int[] limit = Limits[field.Name];
                field.SetValue(this, Math.Max(limit[0], Math.Min(limit[1], number)));
            }
        }
    }
}
}
