// CodeDeck: pick a VS Code setup (profile) before VS Code starts.
//
// The built-in profile is the normal VS Code install (default settings and
// extensions). Every other profile runs the same Code.exe with its own
// --user-data-dir and --extensions-dir, so settings, extensions and signed-in
// accounts are separate. Profiles are created, edited and removed in the
// launcher and listed in profiles.ini.
//
// Usage:
//   CodeDeck.exe                         show the picker
//   CodeDeck.exe C:\path\to\folder       show the picker, then open the folder
//   CodeDeck.exe --profile <id> [path]   skip the picker (id from profiles.ini)
//   CodeDeck.exe --export-icon <file>    write the app icon (app.ico)
//
// Data: profiles.ini, settings.ini and last-choice.txt live in
// %APPDATA%\CodeDeck (CODEDECK_DATA overrides the folder).
// Code.exe is looked up in the usual install folders and on PATH;
// CODEDECK_CODE overrides it.
//
// Look: a borderless rounded window with the native Windows 11 shadow and a
// "liquid glass" look (Acrylic backdrop with a light tint, a sheen, an edge
// glow and a specular rim painted on top), Windows-style caption buttons on the right,
// login-screen style avatars and Apple's system colours. Light or dark follows
// the Windows app theme; CODEDECK_THEME=light|dark overrides it.
// Keys: Left/Right or Tab to select, Enter to open, 1-6 to open directly, Esc to close.
// Settings: the gear caption button or Ctrl+, slides out a drawer of glass sliders
// (live preview, saved per theme in settings.ini) and the UI
// language (Slovak, Russian, Ukrainian or English, also in settings.ini).
// Profiles: the "+" tile or Ctrl+N creates one; the pencil on a tile (or a
// right-click) edits or removes it. The editor is a drawer as well.
//
// Build (C# 5, the .NET Framework compiler that ships with Windows): build.cmd.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// File details (Properties > Details, Task Manager).
[assembly: System.Reflection.AssemblyTitle("CodeDeck")]
[assembly: System.Reflection.AssemblyDescription("A profile launcher for VS Code")]
[assembly: System.Reflection.AssemblyProduct("CodeDeck")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 Illia Turok. MIT License.")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.0")]

namespace CodeDeck
{
    internal sealed class Profile
    {
        public string Id, Name, Subtitle, Glyph;
        public Color GradientFrom, GradientTo;
        public string Root;     // null: the default install; else a folder with data\ and extensions\
        public string Shortcut; // Start Menu shortcut file the launcher created, or null
        public bool Builtin;    // the default-install tile: can be edited, not removed

        private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public string UserDir
        {
            get
            {
                return Root == null
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Code\User")
                    : Path.Combine(Root, @"data\User");
            }
        }

        public string ExtensionsDir
        {
            get { return Root == null ? Path.Combine(Home, @".vscode\extensions") : Path.Combine(Root, "extensions"); }
        }

        public string Arguments
        {
            get
            {
                if (Root == null) return "";
                return "--user-data-dir " + Program.Quote(Path.Combine(Root, "data")) +
                       " --extensions-dir " + Program.Quote(ExtensionsDir);
            }
        }

        public Profile Clone()
        {
            return (Profile)MemberwiseClone();
        }
    }

    // UI language: Slovak, Russian, Ukrainian or English, picked in the settings
    // drawer and saved as "language=ru" in settings.ini. Until then it follows
    // the Windows display language, with English for any other language.
    internal static class Lang
    {
        public static readonly string[] Codes = { "sk", "ru", "uk", "en" };
        public static readonly string[] Names = { "Slovenčina", "Русский", "Українська", "English" };
        public static int Current = SystemDefault();

        private static int SystemDefault()
        {
            int index = Array.IndexOf(Codes, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            return index >= 0 ? index : Array.IndexOf(Codes, "en");
        }

        private const string SettingKey = "language=";

        // key -> { sk, ru, uk, en }
        private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
        {
            { "profile.default", new[] { "Hlavný", "Основной", "Основний", "Main" } },
            { "title", new[] { "Vyberte profil", "Выберите профиль", "Оберіть профіль", "Choose a profile" } },
            { "newProfile", new[] { "Nový profil", "Новый профиль", "Новий профіль", "New profile" } },
            { "editProfile", new[] { "Upraviť profil", "Изменить профиль", "Змінити профіль", "Edit profile" } },
            { "untitled", new[] { "Bez názvu", "Без имени", "Без назви", "Untitled" } },
            { "glass", new[] { "Sklo", "Стекло", "Скло", "Glass" } },
            { "reset", new[] { "Obnoviť", "Сбросить", "Скинути", "Reset" } },
            { "language", new[] { "Jazyk", "Язык", "Мова", "Language" } },
            { "cancel", new[] { "Zrušiť", "Отмена", "Скасувати", "Cancel" } },
            { "create", new[] { "Vytvoriť", "Создать", "Створити", "Create" } },
            { "save", new[] { "Uložiť", "Сохранить", "Зберегти", "Save" } },
            { "name", new[] { "Názov", "Имя", "Ім'я", "Name" } },
            { "subtitle", new[] { "Popis", "Подпись", "Підпис", "Subtitle" } },
            { "namePlaceholder", new[] { "Napríklad Práca", "Например, Работа", "Наприклад, Робота", "For example, Work" } },
            { "subtitlePlaceholder", new[] { "E-mail alebo popis", "Почта или описание", "Пошта або опис", "E-mail or description" } },
            { "icon", new[] { "Ikona", "Иконка", "Іконка", "Icon" } },
            { "color", new[] { "Farba", "Цвет", "Колір", "Color" } },
            { "copying", new[] { "Kopírujem… {0}%", "Копирую… {0}%", "Копіюю… {0}%", "Copying… {0}%" } },
            { "baseHint", new[] {
                "Základ: čo skopírovať (prihlásenia sa nekopírujú)",
                "Основа: что скопировать (вход в аккаунты не копируется)",
                "Основа: що скопіювати (вхід в акаунти не копіюється)",
                "Base: what to copy (sign-ins are not copied)" } },
            { "attachHint", new[] {
                "Pripojiť existujúci priečinok bez kopírovania",
                "Подключить готовую папку как есть, без копирования",
                "Підключити готову папку як є, без копіювання",
                "Attach an existing folder as is, nothing is copied" } },
            { "noneFound", new[] { "Nenašli sa žiadne voľné priečinky .vscode-*", "Свободных папок .vscode-* не найдено",
                "Вільних папок .vscode-* не знайдено", "No unused .vscode-* folders found" } },
            { "findExisting", new[] { "Nájsť existujúce", "Найти готовые", "Знайти готові", "Find existing" } },
            { "back", new[] { "Späť", "Назад", "Назад", "Back" } },
            { "attach", new[] { "Pripojiť", "Подключить", "Підключити", "Attach" } },
            { "errPick", new[] { "Vyberte priečinok", "Выберите папку", "Оберіть папку", "Choose a folder" } },
            { "empty", new[] { "Prázdny", "Пустой", "Порожній", "Empty" } },
            { "like", new[] { "Ako „{0}“", "Как «{0}»", "Як «{0}»", "Like “{0}”" } },
            { "folder", new[] { "Priečinok", "Папка", "Папка", "Folder" } },
            { "defaultInstall", new[] { "Štandardná inštalácia VS Code", "Стандартная установка VS Code",
                "Стандартне встановлення VS Code", "Default VS Code install" } },
            { "remove", new[] { "Odstrániť z launchera", "Убрать из лаунчера", "Прибрати з лаунчера", "Remove from launcher" } },
            { "removeConfirm", new[] { "Naozaj odstrániť?", "Точно убрать?", "Точно прибрати?", "Really remove?" } },
            { "errName", new[] { "Zadajte názov profilu", "Введите имя профиля", "Введіть ім'я профілю", "Enter a profile name" } },
            { "errSave", new[] { "Nepodarilo sa uložiť profiles.ini", "Не удалось сохранить profiles.ini",
                "Не вдалося зберегти profiles.ini", "Could not save profiles.ini" } },
            { "errCreate", new[] { "Profil sa nepodarilo vytvoriť: ", "Не удалось создать профиль: ",
                "Не вдалося створити профіль: ", "Could not create the profile: " } },
            { "errLaunch", new[] { "VS Code sa nepodarilo spustiť:\n", "Не удалось запустить VS Code:\n",
                "Не вдалося запустити VS Code:\n", "Could not start VS Code:\n" } },
            { "errNoCode", new[] {
                "VS Code sa nenašiel. Nainštalujte ho z code.visualstudio.com alebo nastavte CODEDECK_CODE na cestu ku Code.exe.",
                "VS Code не найден. Установите его с code.visualstudio.com или укажите путь к Code.exe в CODEDECK_CODE.",
                "VS Code не знайдено. Встановіть його з code.visualstudio.com або вкажіть шлях до Code.exe у CODEDECK_CODE.",
                "VS Code was not found. Install it from code.visualstudio.com or set CODEDECK_CODE to the path of Code.exe." } },
            { "glass.GlassTop", new[] { "Tónovanie hore", "Тонировка сверху", "Тонування зверху", "Top tint" } },
            { "glass.GlassBottom", new[] { "Tónovanie dole", "Тонировка снизу", "Тонування знизу", "Bottom tint" } },
            { "glass.Sheen", new[] { "Lesk", "Блеск", "Блиск", "Sheen" } },
            { "glass.EdgeGlow", new[] { "Žiara okraja", "Свечение края", "Світіння краю", "Edge glow" } },
            { "glass.EdgeWidth", new[] { "Šírka žiary", "Ширина свечения", "Ширина світіння", "Glow width" } },
            { "glass.RimLight", new[] { "Odlesk na hrane", "Блик по кромке", "Відблиск на краю", "Rim light" } },
            { "glass.RimGlint", new[] { "Odlesk dole", "Отблеск снизу", "Відблиск знизу", "Bottom glint" } },
            { "glass.TileSelected", new[] { "Výplň dlaždice", "Заливка плитки", "Заливка плитки", "Tile fill" } },
            { "glass.TileRim", new[] { "Odlesk dlaždice", "Блик плитки", "Відблиск плитки", "Tile rim" } },
            { "glass.TextShadow", new[] { "Tieň textu", "Тень текста", "Тінь тексту", "Text shadow" } },
        };

        private static string SettingsFile
        {
            get { return Path.Combine(Program.DataDir, "settings.ini"); }
        }

        public static string T(string key)
        {
            string[] row;
            return Table.TryGetValue(key, out row) ? row[Current] : key;
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (string line in File.ReadAllLines(SettingsFile))
                {
                    if (!line.StartsWith(SettingKey)) continue;
                    int index = Array.IndexOf(Codes, line.Substring(SettingKey.Length).Trim());
                    if (index >= 0) Current = index;
                }
            }
            catch (IOException)
            {
                // Keep the Windows language.
            }
        }

        public static void Save()
        {
            try
            {
                // Keep the glass lines, replace the language line.
                var lines = new List<string>();
                if (File.Exists(SettingsFile))
                {
                    foreach (string line in File.ReadAllLines(SettingsFile))
                    {
                        if (!line.StartsWith(SettingKey)) lines.Add(line);
                    }
                }
                lines.Insert(0, SettingKey + Codes[Current]);
                File.WriteAllLines(SettingsFile, lines.ToArray());
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        // The default tile follows the language while it keeps its default
        // name (in any of the four languages); a name the user typed stays.
        public static void LocalizeBuiltins(List<Profile> profiles)
        {
            foreach (Profile p in profiles)
            {
                string[] row;
                if (!p.Builtin || !Table.TryGetValue("profile." + p.Id, out row)) continue;
                if (Array.IndexOf(row, p.Name) >= 0) p.Name = row[Current];
            }
        }
    }

    // profiles.ini, profile folders and Start Menu shortcuts.
    internal static class ProfileStore
    {
        public const int MaxProfiles = 6;

        private static readonly string FilePath = Path.Combine(Program.DataDir, "profiles.ini");
        private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

        // Choices in the editor. Glyphs are Segoe Fluent Icons code points.
        public static readonly string[] Glyphs =
        {
            "\uE7BE", "\uE77B", "\uE821", "\uE80F", "\uE943", "\uE7FC",
            "\uE8D6", "\uE734", "\uE790", "\uE909", "\uE8F1", "\uE706",
        };

        public static readonly Color[,] Gradients =
        {
            { Color.FromArgb(10, 132, 255), Color.FromArgb(94, 92, 230) },
            { Color.FromArgb(255, 159, 10), Color.FromArgb(255, 55, 95) },
            { Color.FromArgb(52, 199, 89), Color.FromArgb(48, 176, 199) },
            { Color.FromArgb(191, 90, 242), Color.FromArgb(255, 55, 95) },
            { Color.FromArgb(255, 69, 58), Color.FromArgb(255, 159, 10) },
            { Color.FromArgb(100, 210, 255), Color.FromArgb(10, 132, 255) },
            { Color.FromArgb(255, 214, 10), Color.FromArgb(255, 159, 10) },
            { Color.FromArgb(99, 230, 226), Color.FromArgb(52, 199, 89) },
            { Color.FromArgb(94, 92, 230), Color.FromArgb(191, 90, 242) },
            { Color.FromArgb(255, 55, 95), Color.FromArgb(191, 90, 242) },
            { Color.FromArgb(172, 142, 104), Color.FromArgb(130, 100, 70) },
            { Color.FromArgb(142, 142, 147), Color.FromArgb(72, 72, 74) },
        };

        // Without profiles.ini: one tile for the normal VS Code install.
        public const string DefaultId = "default";

        public static List<Profile> Defaults()
        {
            return new List<Profile>
            {
                new Profile
                {
                    Id = DefaultId, Name = Lang.T("profile.default"), Subtitle = Environment.UserName,
                    Glyph = "\uE943", GradientFrom = Gradients[0, 0], GradientTo = Gradients[0, 1],
                    Root = null, Builtin = true
                },
            };
        }

        public static List<Profile> Load()
        {
            var list = new List<Profile>();
            try
            {
                if (File.Exists(FilePath))
                {
                    Profile current = null;
                    foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith(";")) continue;
                        if (line.StartsWith("[") && line.EndsWith("]"))
                        {
                            current = new Profile
                            {
                                Id = line.Substring(1, line.Length - 2), Name = "", Subtitle = "",
                                Glyph = Glyphs[2], GradientFrom = Gradients[0, 0], GradientTo = Gradients[0, 1]
                            };
                            list.Add(current);
                            continue;
                        }
                        int eq = line.IndexOf('=');
                        if (current == null || eq < 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        string value = line.Substring(eq + 1).Trim();
                        switch (key)
                        {
                            case "name": current.Name = value; break;
                            case "subtitle": current.Subtitle = value; break;
                            case "glyph": current.Glyph = ParseGlyph(value, current.Glyph); break;
                            case "from": current.GradientFrom = ParseColor(value, current.GradientFrom); break;
                            case "to": current.GradientTo = ParseColor(value, current.GradientTo); break;
                            case "root": current.Root = value.Length == 0 ? null : value; break;
                            case "shortcut": current.Shortcut = value.Length == 0 ? null : value; break;
                            case "builtin": current.Builtin = value == "1"; break;
                        }
                    }
                }
            }
            catch (IOException)
            {
                list.Clear();
            }
            list.RemoveAll(p => string.IsNullOrEmpty(p.Name) || string.IsNullOrEmpty(p.Id));
            if (list.Count > MaxProfiles) list.RemoveRange(MaxProfiles, list.Count - MaxProfiles);
            return list.Count == 0 ? Defaults() : list;
        }

        public static bool Save(List<Profile> profiles)
        {
            var text = new StringBuilder();
            text.AppendLine("; CodeDeck profiles. Written by the launcher; section order = tile order.");
            foreach (Profile p in profiles)
            {
                text.AppendLine();
                text.AppendLine("[" + p.Id + "]");
                text.AppendLine("name=" + p.Name);
                text.AppendLine("subtitle=" + p.Subtitle);
                text.AppendLine("glyph=" + ((int)p.Glyph[0]).ToString("X4"));
                text.AppendLine("from=" + Hex(p.GradientFrom));
                text.AppendLine("to=" + Hex(p.GradientTo));
                text.AppendLine("root=" + (p.Root ?? ""));
                text.AppendLine("shortcut=" + (p.Shortcut ?? ""));
                text.AppendLine("builtin=" + (p.Builtin ? "1" : "0"));
            }
            try
            {
                File.WriteAllText(FilePath, text.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static string Hex(Color c)
        {
            return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        private static Color ParseColor(string value, Color fallback)
        {
            int rgb;
            if (value.Length != 6 || !int.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out rgb))
                return fallback;
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }

        private static string ParseGlyph(string value, string fallback)
        {
            int code;
            if (!int.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out code) || code <= 0 || code > 0xFFFF)
                return fallback;
            return ((char)code).ToString();
        }

        // ---------- Folders ----------

        private static readonly Dictionary<char, string> Translit = BuildTranslit();

        private static Dictionary<char, string> BuildTranslit()
        {
            string[] pairs =
            {
                "аa", "бb", "вv", "гg", "дd", "еe", "ёyo", "жzh", "зz", "иi", "йy", "кk", "лl", "мm",
                "нn", "оo", "пp", "рr", "сs", "тt", "уu", "фf", "хkh", "цts", "чch", "шsh", "щshch",
                "ъ", "ыy", "ь", "эe", "юyu", "яya", "іi", "їyi", "єye", "ґg",
            };
            var map = new Dictionary<char, string>();
            foreach (string pair in pairs) map[pair[0]] = pair.Substring(1);
            return map;
        }

        // ASCII folder name from the profile name ("Работа" -> "rabota").
        public static string Slug(string name)
        {
            var slug = new StringBuilder();
            foreach (char ch in name.ToLowerInvariant())
            {
                string latin;
                // Latin letters with diacritics lose them ("č" -> "c"); this runs after
                // the Cyrillic table, because "й" or "ї" would decompose as well.
                char basic = ch.ToString().Normalize(NormalizationForm.FormD)[0];
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) slug.Append(ch);
                else if (Translit.TryGetValue(ch, out latin)) slug.Append(latin);
                else if (basic >= 'a' && basic <= 'z') slug.Append(basic);
                else if (slug.Length > 0 && slug[slug.Length - 1] != '-') slug.Append('-');
            }
            string result = slug.ToString().Trim('-');
            // Short enough that the deepest extension file stays under MAX_PATH.
            if (result.Length > 20) result = result.Substring(0, 20).Trim('-');
            return result.Length == 0 ? "profile" : result;
        }

        // ---------- Existing folders ("Find existing" in the editor) ----------

        // %USERPROFILE%\.vscode-* folders with a data\ folder (a user-data-dir) that
        // no tile uses, for example the folders of profiles removed from the
        // launcher. Runs only when the user asks for it.
        public static List<string> FindUnused(List<Profile> existing)
        {
            var result = new List<string>();
            try
            {
                foreach (string dir in Directory.GetDirectories(Home, ".vscode-*"))
                {
                    if (!Directory.Exists(Path.Combine(dir, "data"))) continue;
                    string full = Path.GetFullPath(dir).TrimEnd('\\');
                    bool used = existing.Exists(p => p.Root != null &&
                        string.Equals(Path.GetFullPath(p.Root).TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase));
                    if (!used) result.Add(full);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        // A name for a found folder: the "[Name]" of its window title (set when
        // the launcher created it), else the folder name without ".vscode-".
        public static string NameFromFolder(string root)
        {
            try
            {
                string settings = Path.Combine(root, @"data\User\settings.json");
                if (File.Exists(settings))
                {
                    Match match = Regex.Match(File.ReadAllText(settings, Encoding.UTF8),
                        "\"window\\.title\"\\s*:\\s*\"\\[([^\\]\"]+)\\]");
                    if (match.Success) return match.Groups[1].Value.Trim();
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            string name = Path.GetFileName(root);
            if (name.StartsWith(".vscode-")) name = name.Substring(8);
            name = name.Replace('-', ' ').Trim();
            return name.Length == 0 ? "VS Code" : char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        // Uses the folder as it is: nothing is copied and no file is changed.
        public static void Attach(Profile profile, string root, List<Profile> existing)
        {
            string folder = Path.GetFileName(root);
            string slug = Slug(folder.StartsWith(".vscode-") ? folder.Substring(8) : folder);
            string id = slug;
            for (int n = 2; id == DefaultId || existing.Exists(p => p.Id == id); n++)
            {
                id = slug + "-" + n;
            }
            profile.Id = id;
            profile.Root = root;
        }

        // Picks a free id and folder: %USERPROFILE%\.vscode-<slug>[-2, -3, ...].
        public static void AssignRoot(Profile profile, List<Profile> existing)
        {
            string slug = Slug(profile.Name);
            string candidate = slug;
            for (int n = 2; ; n++)
            {
                string id = candidate;
                bool taken = id == DefaultId ||
                             existing.Exists(p => p.Id == id) ||
                             Directory.Exists(Path.Combine(Home, ".vscode-" + id));
                if (!taken) break;
                candidate = slug + "-" + n;
            }
            profile.Id = candidate;
            profile.Root = Path.Combine(Home, ".vscode-" + candidate);
        }

        // Creates the profile's folders. With a source profile it copies its
        // settings, key bindings, snippets and extensions (not accounts or state).
        // Runs on a worker thread; progress gets 0..1.
        public static void CreateFiles(Profile profile, Profile source, Action<float> progress)
        {
            Directory.CreateDirectory(profile.UserDir);
            Directory.CreateDirectory(profile.ExtensionsDir);
            if (source != null)
            {
                CopyIfExists(Path.Combine(source.UserDir, "settings.json"), Path.Combine(profile.UserDir, "settings.json"));
                CopyIfExists(Path.Combine(source.UserDir, "keybindings.json"), Path.Combine(profile.UserDir, "keybindings.json"));
                string snippets = Path.Combine(source.UserDir, "snippets");
                if (Directory.Exists(snippets)) CopyTree(snippets, Path.Combine(profile.UserDir, "snippets"), null);

                string extensions = source.ExtensionsDir;
                if (Directory.Exists(extensions))
                {
                    CopyTree(extensions, profile.ExtensionsDir, progress);
                    RewriteExtensionPaths(Path.Combine(profile.ExtensionsDir, "extensions.json"),
                        extensions, profile.ExtensionsDir);
                }
            }
            SetWindowTitle(Path.Combine(profile.UserDir, "settings.json"), profile.Name);
            progress(1f);
        }

        private static void CopyIfExists(string from, string to)
        {
            if (File.Exists(from)) File.Copy(from, to, true);
        }

        private static void CopyTree(string from, string to, Action<float> progress)
        {
            string[] files = Directory.GetFiles(from, "*", SearchOption.AllDirectories);
            var sizes = new long[files.Length];
            long total = 0, done = 0;
            for (int i = 0; i < files.Length; i++)
            {
                sizes[i] = new FileInfo(files[i]).Length;
                total += sizes[i];
            }
            DateTime reported = DateTime.MinValue;
            for (int i = 0; i < files.Length; i++)
            {
                string target = Path.Combine(to, files[i].Substring(from.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(files[i], target, true);
                done += sizes[i];
                if (progress != null && (DateTime.Now - reported).TotalMilliseconds > 60)
                {
                    progress(total == 0 ? 1f : (float)done / total);
                    reported = DateTime.Now;
                }
            }
        }

        // extensions.json stores absolute locations; point them at the copy.
        private static void RewriteExtensionPaths(string file, string fromDir, string toDir)
        {
            if (!File.Exists(file)) return;
            string text = File.ReadAllText(file);
            string fromUri = "/" + fromDir.Replace('\\', '/') + "/";
            string toUri = "/" + toDir.Replace('\\', '/') + "/";
            text = Regex.Replace(text, Regex.Escape(fromUri), m => toUri, RegexOptions.IgnoreCase);
            string fromJson = fromDir.Replace("\\", "\\\\") + "\\\\";
            string toJson = toDir.Replace("\\", "\\\\") + "\\\\";
            text = Regex.Replace(text, Regex.Escape(fromJson), m => toJson, RegexOptions.IgnoreCase);
            // The cached "external" form: file:///c%3A/Users/... (VS Code reuses it as the URI string).
            string fromEncoded = fromDir.Substring(0, 1) + "%3A" + fromDir.Substring(2).Replace('\\', '/') + "/";
            string toEncoded = toDir.Substring(0, 1).ToLowerInvariant() + "%3A" + toDir.Substring(2).Replace('\\', '/') + "/";
            text = Regex.Replace(text, Regex.Escape(fromEncoded), m => toEncoded, RegexOptions.IgnoreCase);
            File.WriteAllText(file, text, new UTF8Encoding(false));
        }

        // Sets "window.title": "[Name] ...", so the VS Code window shows which
        // profile it is.
        public static void SetWindowTitle(string settingsFile, string name)
        {
            string text = File.Exists(settingsFile) ? File.ReadAllText(settingsFile) : "{\n}\n";
            string escaped = name.Replace("\\", "\\\\").Replace("\"", "\\\"");
            string setting = "\"window.title\": \"[" + escaped +
                "] ${dirty}${activeEditorShort}${separator}${rootName}${separator}${appName}\"";
            var existing = new Regex("\"window\\.title\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"");
            if (existing.IsMatch(text))
            {
                text = existing.Replace(text, m => setting, 1);
            }
            else
            {
                int brace = text.IndexOf('{');
                if (brace < 0)
                {
                    text = "{\n}\n";
                    brace = 0;
                }
                bool empty = text.Substring(brace + 1).TrimStart().StartsWith("}");
                text = text.Insert(brace + 1, "\n    " + setting + (empty ? "\n" : ","));
            }
            File.WriteAllText(settingsFile, text, new UTF8Encoding(false));
        }

        // ---------- Start Menu shortcuts ----------

        // IShellLinkW directly: WScript.Shell fails to save a .lnk whose path
        // has Cyrillic in it ("VS Code - Работа.lnk").
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink
        {
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, int flags);
            void GetIDList(out IntPtr idList);
            void SetIDList(IntPtr idList);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int showCmd);
            void SetShowCmd(int showCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int max, out int icon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int icon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, int reserved);
            void Resolve(IntPtr hwnd, int flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }

        public static string CreateShortcut(Profile profile)
        {
            string name = "VS Code - " + SafeFileName(profile.Name) + ".lnk";
            var link = (IShellLinkW)new ShellLink();
            try
            {
                link.SetPath(Program.CodeExe);
                link.SetArguments(profile.Arguments);
                link.SetIconLocation(Program.CodeExe, 0);
                link.SetWorkingDirectory(Home);
                link.SetDescription("VS Code: " + profile.Name);
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(Path.Combine(StartMenu, name), true);
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
            return name;
        }

        public static void DeleteShortcut(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            string path = Path.Combine(StartMenu, name);
            if (File.Exists(path)) File.Delete(path);
        }

        private static string SafeFileName(string name)
        {
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            return name;
        }
    }

    internal sealed class GlassSetting
    {
        public readonly string Key;
        public readonly int Max;
        public readonly bool Pixels; // shown as px; otherwise as a percentage of Max

        public GlassSetting(string key, int max, bool pixels)
        {
            Key = key;
            Max = max;
            Pixels = pixels;
        }

        public string Label
        {
            get { return Lang.T("glass." + Key); }
        }

        public string Format(int value)
        {
            return Pixels ? value + " px" : (int)Math.Round(value * 100.0 / Max) + "%";
        }
    }

    internal sealed class Theme
    {
        public bool IsDark;
        public Color BackgroundTop, BackgroundBottom, Text, Secondary, Disabled;
        public Color TileSelected, CaptionHover, Accent, Border, AvatarShadow, TextShadow;

        // Liquid-glass look over the blurred backdrop: a light tint (top and
        // bottom), a sheen across the top, a glow along the edge (the "lens"),
        // and a specular rim that is brightest at the top left (alpha values).
        public Color GlassTop, GlassBottom;
        public int Sheen, EdgeGlow, EdgeWidth, RimLight, RimGlint, TileRim;

        // ---------- Glass settings (the sliders in the settings drawer) ----------

        // Two columns of five, in drawer order. Colours are adjusted by alpha only.
        public static readonly GlassSetting[] Settings =
        {
            new GlassSetting("GlassTop", 255, false),
            new GlassSetting("GlassBottom", 255, false),
            new GlassSetting("Sheen", 255, false),
            new GlassSetting("EdgeGlow", 255, false),
            new GlassSetting("EdgeWidth", 40, true),
            new GlassSetting("RimLight", 255, false),
            new GlassSetting("RimGlint", 255, false),
            new GlassSetting("TileSelected", 255, false),
            new GlassSetting("TileRim", 255, false),
            new GlassSetting("TextShadow", 255, false),
        };

        private static readonly string SettingsFile = Path.Combine(Program.DataDir, "settings.ini");

        public int Get(string key)
        {
            switch (key)
            {
                case "GlassTop": return GlassTop.A;
                case "GlassBottom": return GlassBottom.A;
                case "Sheen": return Sheen;
                case "EdgeGlow": return EdgeGlow;
                case "EdgeWidth": return EdgeWidth;
                case "RimLight": return RimLight;
                case "RimGlint": return RimGlint;
                case "TileSelected": return TileSelected.A;
                case "TileRim": return TileRim;
                case "TextShadow": return TextShadow.A;
            }
            throw new ArgumentException("Unknown setting: " + key);
        }

        public void Set(string key, int value)
        {
            switch (key)
            {
                case "GlassTop": GlassTop = Color.FromArgb(value, GlassTop); break;
                case "GlassBottom": GlassBottom = Color.FromArgb(value, GlassBottom); break;
                case "Sheen": Sheen = value; break;
                case "EdgeGlow": EdgeGlow = value; break;
                case "EdgeWidth": EdgeWidth = value; break;
                case "RimLight": RimLight = value; break;
                case "RimGlint": RimGlint = value; break;
                case "TileSelected": TileSelected = Color.FromArgb(value, TileSelected); break;
                case "TileRim": TileRim = value; break;
                case "TextShadow": TextShadow = Color.FromArgb(value, TextShadow); break;
                default: throw new ArgumentException("Unknown setting: " + key);
            }
        }

        public void ResetGlass()
        {
            Theme defaults = IsDark ? Dark() : Light();
            foreach (GlassSetting s in Settings) Set(s.Key, defaults.Get(s.Key));
        }

        // settings.ini holds "dark.Sheen=18"-style lines for both themes.
        private string Prefix
        {
            get { return IsDark ? "dark." : "light."; }
        }

        private void LoadGlass()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (string line in File.ReadAllLines(SettingsFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0 || !line.StartsWith(Prefix)) continue;
                    string key = line.Substring(Prefix.Length, eq - Prefix.Length).Trim();
                    int value;
                    if (!int.TryParse(line.Substring(eq + 1).Trim(), out value)) continue;
                    foreach (GlassSetting s in Settings)
                    {
                        if (s.Key == key) Set(key, Math.Max(0, Math.Min(s.Max, value)));
                    }
                }
            }
            catch (IOException)
            {
                // Keep the defaults.
            }
        }

        public void SaveGlass()
        {
            try
            {
                // Keep the other theme's lines, replace this theme's.
                var lines = new List<string>();
                if (File.Exists(SettingsFile))
                {
                    foreach (string line in File.ReadAllLines(SettingsFile))
                    {
                        if (!line.StartsWith(Prefix)) lines.Add(line);
                    }
                }
                foreach (GlassSetting s in Settings) lines.Add(Prefix + s.Key + "=" + Get(s.Key));
                File.WriteAllLines(SettingsFile, lines.ToArray());
            }
            catch (IOException)
            {
                // Settings are a convenience; ignore failures.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static Theme Dark()
        {
            var t = new Theme();
            t.IsDark = true;
            t.EdgeWidth = 10;
            t.BackgroundTop = Color.FromArgb(44, 44, 46);
            t.BackgroundBottom = Color.FromArgb(28, 28, 30);
            t.GlassTop = Color.FromArgb(24, 24, 24, 28);
            t.GlassBottom = Color.FromArgb(56, 12, 12, 14);
            t.Sheen = 18;
            t.EdgeGlow = 16;
            t.RimLight = 170;
            t.RimGlint = 80;
            t.TileRim = 130;
            t.TextShadow = Color.FromArgb(110, 0, 0, 0);
            t.Text = Color.FromArgb(245, 245, 247);
            t.Secondary = Color.FromArgb(180, 180, 186);
            t.Disabled = Color.FromArgb(90, 255, 255, 255);
            t.TileSelected = Color.FromArgb(26, 255, 255, 255);
            t.CaptionHover = Color.FromArgb(24, 255, 255, 255);
            t.Accent = Color.FromArgb(10, 132, 255);
            t.Border = Color.FromArgb(58, 58, 60);
            t.AvatarShadow = Color.FromArgb(12, 0, 0, 0);
            return t;
        }

        public static Theme Light()
        {
            var t = new Theme();
            t.IsDark = false;
            t.EdgeWidth = 10;
            t.BackgroundTop = Color.FromArgb(255, 255, 255);
            t.BackgroundBottom = Color.FromArgb(242, 242, 247);
            t.GlassTop = Color.FromArgb(90, 255, 255, 255);
            t.GlassBottom = Color.FromArgb(60, 248, 248, 252);
            t.Sheen = 70;
            t.EdgeGlow = 34;
            t.RimLight = 255;
            t.RimGlint = 150;
            t.TileRim = 255;
            t.TextShadow = Color.FromArgb(90, 255, 255, 255);
            t.Text = Color.FromArgb(29, 29, 31);
            t.Secondary = Color.FromArgb(80, 80, 86);
            t.Disabled = Color.FromArgb(80, 0, 0, 0);
            t.TileSelected = Color.FromArgb(90, 255, 255, 255);
            t.CaptionHover = Color.FromArgb(16, 0, 0, 0);
            t.Accent = Color.FromArgb(0, 122, 255);
            t.Border = Color.FromArgb(209, 209, 214);
            t.AvatarShadow = Color.FromArgb(6, 0, 0, 0);
            return t;
        }

        public static Theme FromSystem()
        {
            Theme t = SystemDefault();
            t.LoadGlass();
            return t;
        }

        private static Theme SystemDefault()
        {
            string forced = Environment.GetEnvironmentVariable("CODEDECK_THEME");
            if (forced == "light") return Light();
            if (forced == "dark") return Dark();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return value is int && (int)value != 0 ? Light() : Dark();
                }
            }
            catch (Exception)
            {
                return Dark();
            }
        }
    }

    // The app's own logo, after the user's design (docs/icon.svg): a light
    // glass tile with a stack of cards, the front one dark with a white
    // "</>". Enlarged and centred at the user's request, so it reads on the
    // taskbar and the desktop. Coordinates are in a 256 box. Rendered to a
    // bitmap, because the soft shadows need a real blur. Used for app.ico and
    // the window's own icons.
    internal static class Logo
    {
        private static readonly Color GlassFrom = Color.FromArgb(0xF4, 0xF4, 0xF5);
        private static readonly Color GlassTo = Color.FromArgb(0xD4, 0xD4, 0xD8);
        private static readonly Color CardFrom = Color.FromArgb(0x27, 0x27, 0x2A);
        private static readonly Color CardTo = Color.FromArgb(0x09, 0x09, 0x0B);
        private static readonly Color Ink = Color.FromArgb(0x18, 0x18, 0x1B);

        // The card stack: three cards, each Step up and right of the one in
        // front. The whole stack is centred, so the front card is only Step
        // off centre. Small icons get a larger front card.
        private const float CardRadius = 36;

        // The top left of the drawn part of the 256 box (Box and Pt).
        private static PointF origin;

        public static Bitmap Render(int size)
        {
            // Small icons (taskbar, Explorer lists) lose the shadows and the
            // rim, get a fuller tile and bolder strokes.
            bool small = size <= 32;
            origin = PointF.Empty;
            float k = size / 256f;
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // The glass tile.
                RectangleF tile = small ? Box(6, 6, 244, 244, k) : Box(14, 10, 228, 228, k);
                float tileRadius = small ? 60 : 56;
                if (!small) Shadow(g, size, tile, tileRadius * k, 5 * k, 5 * k, 0.26f);
                using (GraphicsPath shape = Rounded(tile, tileRadius * k))
                {
                    using (Brush fill = Diagonal(tile, GlassFrom, GlassTo))
                    {
                        g.FillPath(fill, shape);
                    }
                    if (small)
                    {
                        // Keeps the light tile apart from a light taskbar.
                        using (var outline = new Pen(Color.FromArgb(60, 0, 0, 0), Math.Max(1f, 5 * k)))
                        {
                            g.DrawPath(outline, shape);
                        }
                    }
                }

                // The cards, centred on the tile.
                float Card = small ? 172 : 150, Step = small ? 9 : 8;
                float FrontX = 128 - (Card + 2 * Step) / 2, FrontY = FrontX + 2 * Step;
                float dy = (tile.Y / k + tile.Height / k / 2) - 128; // the tile's centre may sit above 128
                FillRounded(g, Box(FrontX + 2 * Step, FrontY - 2 * Step + dy, Card, Card, k), CardRadius * k,
                    Color.FromArgb(small ? 50 : 36, Ink));
                FillRounded(g, Box(FrontX + Step, FrontY - Step + dy, Card, Card, k), CardRadius * k,
                    Color.FromArgb(small ? 90 : 70, Ink));
                RectangleF card = Box(FrontX, FrontY + dy, Card, Card, k);
                if (!small) Shadow(g, size, card, CardRadius * k, 4 * k, 4 * k, 0.25f);
                using (GraphicsPath shape = Rounded(card, CardRadius * k))
                using (Brush fill = Diagonal(card, CardFrom, CardTo))
                {
                    g.FillPath(fill, shape);
                }

                // "</>", the SVG's shape scaled with the card (110 -> 150).
                float cx = FrontX + Card / 2, cy = FrontY + dy + Card / 2, s = Card / 110f;
                float stroke = small ? Math.Max(1.6f, 21 * k) : 15 * k;
                using (var pen = new Pen(Color.White, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new[] { Pt(cx - 19 * s, cy - 17 * s, k), Pt(cx - 33 * s, cy, k), Pt(cx - 19 * s, cy + 17 * s, k) });
                    g.DrawLine(pen, Pt(cx - 6 * s, cy + 21 * s, k), Pt(cx + 6 * s, cy - 21 * s, k));
                    g.DrawLines(pen, new[] { Pt(cx + 19 * s, cy - 17 * s, k), Pt(cx + 33 * s, cy, k), Pt(cx + 19 * s, cy + 17 * s, k) });
                }

                if (!small)
                {
                    // The bright top edge, fading downwards.
                    RectangleF edge = tile;
                    edge.Inflate(-1.25f * k, -1.25f * k);
                    var edgeArea = new RectangleF(edge.X, edge.Y - 1, edge.Width, edge.Height + 2);
                    using (var brush = new LinearGradientBrush(edgeArea, Color.FromArgb(230, 255, 255, 255),
                        Color.FromArgb(20, 255, 255, 255), LinearGradientMode.Vertical))
                    using (var pen = new Pen(brush, 2.5f * k))
                    using (GraphicsPath shape = Rounded(edge, (tileRadius - 1.25f) * k))
                    {
                        g.DrawPath(pen, shape);
                    }
                }
            }
            return bitmap;
        }

        private static RectangleF Box(float x, float y, float width, float height, float k)
        {
            return new RectangleF((x - origin.X) * k, (y - origin.Y) * k, width * k, height * k);
        }

        private static PointF Pt(float x, float y, float k)
        {
            return new PointF((x - origin.X) * k, (y - origin.Y) * k);
        }

        // Top left to bottom right, like the SVG's x1=0 y1=0 x2=1 y2=1. The
        // brush area is a little larger, so GDI+ does not wrap at the edge.
        private static Brush Diagonal(RectangleF r, Color from, Color to)
        {
            RectangleF area = r;
            area.Inflate(1, 1);
            return new LinearGradientBrush(area, from, to, 45f);
        }

        private static void FillRounded(Graphics g, RectangleF r, float radius, Color color)
        {
            using (GraphicsPath shape = Rounded(r, radius))
            using (var brush = new SolidBrush(color))
            {
                g.FillPath(brush, shape);
            }
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // A drop shadow like SVG's feGaussianBlur + feOffset: the shape moved
        // down, blurred (three box blurs approximate a Gaussian) and drawn in
        // black at the given opacity.
        private static void Shadow(Graphics g, int size, RectangleF r, float radius, float blur, float dy, float opacity)
        {
            using (var mask = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics m = Graphics.FromImage(mask))
                using (GraphicsPath shape = Rounded(new RectangleF(r.X, r.Y + dy, r.Width, r.Height), radius))
                {
                    m.Clear(Color.Transparent);
                    m.SmoothingMode = SmoothingMode.AntiAlias;
                    m.FillPath(Brushes.Black, shape);
                }

                var rect = new Rectangle(0, 0, size, size);
                BitmapData data = mask.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                var pixels = new int[size * size];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

                var alpha = new float[pixels.Length];
                for (int i = 0; i < pixels.Length; i++) alpha[i] = (pixels[i] >> 24) & 0xFF;
                // Three passes of width w have the variance of a Gaussian when w^2 = 4 sigma^2 + 1.
                int box = (int)Math.Round((Math.Sqrt(4 * blur * blur + 1) - 1) / 2);
                var temp = new float[alpha.Length];
                for (int pass = 0; pass < 3 && box > 0; pass++)
                {
                    BoxBlur(alpha, temp, size, box, true);
                    BoxBlur(temp, alpha, size, box, false);
                }
                for (int i = 0; i < pixels.Length; i++)
                {
                    int a = (int)Math.Round(Math.Min(255f, alpha[i] * opacity));
                    pixels[i] = a << 24;
                }

                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                mask.UnlockBits(data);
                g.DrawImage(mask, rect);
            }
        }

        // One box-blur pass along rows or columns; pixels outside count as 0.
        private static void BoxBlur(float[] source, float[] target, int size, int radius, bool rows)
        {
            float width = 2 * radius + 1;
            for (int line = 0; line < size; line++)
            {
                float sum = 0;
                for (int i = -radius; i <= radius; i++) sum += At(source, size, line, i, rows);
                for (int i = 0; i < size; i++)
                {
                    target[rows ? line * size + i : i * size + line] = sum / width;
                    sum += At(source, size, line, i + radius + 1, rows) - At(source, size, line, i - radius, rows);
                }
            }
        }

        private static float At(float[] source, int size, int line, int i, bool rows)
        {
            if (i < 0 || i >= size) return 0;
            return source[rows ? line * size + i : i * size + line];
        }

        // A multi-size .ico with PNG images (Windows Vista and later read these).
        public static void WriteIcon(string path)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            var images = new List<byte[]>();
            foreach (int size in sizes)
            {
                using (Bitmap bitmap = Render(size))
                using (var png = new MemoryStream())
                {
                    bitmap.Save(png, ImageFormat.Png);
                    images.Add(png.ToArray());
                }
            }
            using (var file = new BinaryWriter(File.Create(path)))
            {
                file.Write((short)0);
                file.Write((short)1);
                file.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    file.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    file.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    file.Write((byte)0);
                    file.Write((byte)0);
                    file.Write((short)1);
                    file.Write((short)32);
                    file.Write(images[i].Length);
                    file.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images) file.Write(image);
            }
        }
    }

    internal static class Program
    {
        internal static readonly string AppDir = Path.GetDirectoryName(Application.ExecutablePath);

        // profiles.ini, settings.ini and last-choice.txt. Not next to the exe,
        // which may sit in a folder the user cannot write to.
        internal static readonly string DataDir = FindDataDir();

        // null when VS Code is not installed.
        internal static readonly string CodeExe = FindCode();

        private static readonly string StateFile = Path.Combine(DataDir, "last-choice.txt");
        private static readonly string[] DataFiles = { "profiles.ini", "settings.ini", "last-choice.txt" };

        // The tiles, in order. Loaded from profiles.ini (default: the normal install).
        internal static List<Profile> Profiles;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static string FindDataDir()
        {
            string forced = Environment.GetEnvironmentVariable("CODEDECK_DATA");
            if (!string.IsNullOrEmpty(forced)) return forced;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CodeDeck");
        }

        // Where earlier versions kept the data files, newest first: under the
        // old name "VS Code Launcher" in %APPDATA% (only when the data folder
        // is not overridden), then next to the exe.
        private static IEnumerable<string> LegacyDataDirs()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEDECK_DATA")))
                yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VSCodeLauncher");
            yield return AppDir;
        }

        // The user install, the machine-wide install, then "code" on PATH.
        private static string FindCode()
        {
            string forced = Environment.GetEnvironmentVariable("CODEDECK_CODE");
            if (!string.IsNullOrEmpty(forced)) return File.Exists(forced) ? forced : null;

            var candidates = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\Microsoft VS Code\Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft VS Code\Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft VS Code\Code.exe"),
            };
            // PATH holds "<install>\bin", which has code.cmd; Code.exe is one level up.
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in path.Split(';'))
            {
                try
                {
                    string trimmed = dir.Trim().Trim('"');
                    if (trimmed.Length > 0 && File.Exists(Path.Combine(trimmed, "code.cmd")))
                        candidates.Add(Path.Combine(Path.GetDirectoryName(trimmed.TrimEnd('\\')), "Code.exe"));
                }
                catch (ArgumentException)
                {
                    // A malformed PATH entry.
                }
            }
            foreach (string candidate in candidates)
            {
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        // Copies the data files of an earlier version over once, from the first
        // legacy folder that has a profiles.ini. The old files stay.
        private static void PrepareDataDir()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                if (File.Exists(Path.Combine(DataDir, "profiles.ini"))) return;
                foreach (string dir in LegacyDataDirs())
                {
                    if (string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetFullPath(DataDir).TrimEnd('\\'),
                            StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(Path.Combine(dir, "profiles.ini"))) continue;
                    foreach (string name in DataFiles)
                    {
                        string old = Path.Combine(dir, name);
                        if (File.Exists(old)) File.Copy(old, Path.Combine(DataDir, name), false);
                    }
                    return;
                }
            }
            catch (IOException)
            {
                // Start with the defaults.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length == 2 && args[0] == "--export-icon")
            {
                Logo.WriteIcon(args[1]);
                return 0;
            }

            PrepareDataDir();
            Lang.Load();
            if (CodeExe == null)
            {
                MessageBox.Show(Lang.T("errNoCode"), "CodeDeck",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }

            Profiles = ProfileStore.Load();
            Lang.LocalizeBuiltins(Profiles);

            // --profile <id> skips the picker; everything else goes to VS Code.
            var passArgs = new List<string>(args);
            string id = null;
            if (passArgs.Count > 1 && passArgs[0] == "--profile")
            {
                id = passArgs[1];
                passArgs.RemoveRange(0, 2);
            }
            if (id != null)
            {
                Profile profile = Profiles.Find(p => p.Id == id);
                if (profile != null)
                {
                    Launch(profile, passArgs);
                    return 0;
                }
            }

            Application.Run(new LauncherForm(passArgs));
            return 0;
        }

        internal static void Launch(Profile profile, IList<string> passArgs)
        {
            var arguments = new StringBuilder(profile.Arguments);
            foreach (string arg in passArgs)
            {
                if (arguments.Length > 0) arguments.Append(' ');
                arguments.Append(Quote(arg));
            }

            var startInfo = new ProcessStartInfo(CodeExe, arguments.ToString());
            startInfo.UseShellExecute = false;
            Process.Start(startInfo);
            SaveLastChoice(profile.Id);
        }

        internal static string LastChoice()
        {
            try
            {
                return File.Exists(StateFile) ? File.ReadAllText(StateFile).Trim() : "";
            }
            catch (IOException)
            {
                return "";
            }
        }

        private static void SaveLastChoice(string id)
        {
            try
            {
                File.WriteAllText(StateFile, id);
            }
            catch (IOException)
            {
                // Remembering the choice is a convenience; ignore failures.
            }
        }

        internal static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }

    internal sealed class LauncherForm : Form
    {
        // Layout in logical pixels (96 DPI); S() scales to the real DPI.
        // The window is at least 560 wide and grows with the number of tiles.
        private const float MinWindowWidth = 560, WindowHeight = 330, SideMargin = 48;
        private const float TileWidth = 200, TileHeight = 184, TileGap = 24, TileTop = 116;
        private const float AvatarSize = 88;
        private const float TitleTop = 50;
        private const float CaptionButtonWidth = 46, CaptionButtonHeight = 32;

        // Caption buttons, left to right, as in Windows; extra buttons go left of minimize.
        private const int CaptionButtonCount = 4;
        private const int SettingsButton = 0, MinimizeButton = 1, MaximizeButton = 2, CloseButton = 3;
        private const float CaptionGlyphSize = 10;
        private static readonly Color CloseHover = Color.FromArgb(196, 43, 28);
        private static readonly Color Danger = Color.FromArgb(255, 69, 58);

        // Drawers slide out below the tiles (the window grows), so the window
        // stays active and its glass stays live. An inactive window loses its
        // Acrylic, so separate settings or editor windows would not work.
        private enum Drawer { None, Settings, Editor }
        private const float SettingsDrawerHeight = 304, EditorDrawerHeight = 284;
        private const float LanguageRowTop = 262;
        // Drawer content is laid out in a 560-wide block centred in the window.
        private const float DrawerColumnWidth = 232, DrawerRowsTop = 52, DrawerRowHeight = 40;
        private static readonly float[] DrawerColumns = { 32, 296 };
        private const int RowsPerColumn = 5;
        private const float KnobSize = 16, TrackHeight = 4;

        // Editor hit codes.
        private const int HitNone = 0, HitName = 1, HitSubtitle = 2, HitCancel = 3, HitSubmit = 4,
            HitRemove = 5, HitFind = 6, HitIcon = 100, HitColor = 200, HitBase = 300, HitFound = 400;
        private const int MaxFound = 6;
        private const int IconColumns = 6;
        private const float CellSize = 38;
        private const int NameMax = 24, SubtitleMax = 40;

        private readonly IList<string> passArgs;
        private readonly Theme theme = Theme.FromSystem();
        private readonly float scale;
        private readonly Font titleFont, nameFont, subtitleFont, glyphFont, captionIconFont, labelFont;
        private readonly Font fieldFont, cellGlyphFont, pencilFont;
        private readonly Icon appIcon;
        private IntPtr bigIcon, smallIcon; // exact-size window icons (WM_SETICON)
        private readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer caretTimer = new System.Windows.Forms.Timer();
        private readonly Bitmap measureBitmap = new Bitmap(1, 1);
        private readonly Graphics measure;
        private readonly StringFormat typographic;

        private float[] highlight = new float[0];
        private bool glass;           // true when the Acrylic backdrop is active
        private int selected;
        private int captionHover = -1;
        private int pencilHover = -1;
        private bool active = true;

        private Drawer drawerMode = Drawer.None;    // the drawer asked for
        private Drawer drawerContent = Drawer.None; // the drawer drawn (stays while closing)
        private float drawerPx;                     // current drawer height, logical px
        private int sliderDrag = -1;  // index into Theme.Settings while dragging
        private int sliderHover = -1;
        private int languageHover = -1;
        private bool resetHover;
        private bool settingsDirty;

        // Profile editor.
        private bool editingNew;
        private int editIndex = -1;
        private Profile draft;
        private int baseChoice;        // 0 = empty, i + 1 = copy of Profiles[i]
        private bool attachMode;       // a new profile attaches a found folder instead
        private List<string> found = new List<string>(); // folders from "Find existing"
        private int foundChoice = -1;
        private string autoName;       // the name filled in from a found folder
        private int focusField = -1;   // 0 = name, 1 = subtitle
        private readonly int[] caret = new int[2];
        private bool selectAll, caretOn;
        private int editorHover = HitNone;
        private bool removeArmed, busy;
        private float busyProgress;
        private string editorError;

        public LauncherForm(IList<string> passArgs)
        {
            this.passArgs = passArgs;

            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                scale = screen.DpiX / 96f;
            }

            // Painting is done into our own bitmap (see OnPaint), so no WinForms double buffer.
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, false);

            Text = "CodeDeck";
            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = appIcon;
            // A captioned window keeps the native Windows 11 shadow and rounded
            // corners; WM_NCCALCSIZE below hides the caption and borders.
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.Black;
            Size = new Size((int)Math.Round(S(LogicalWidth)), (int)Math.Round(S(WindowHeight)));
            KeyPreview = true;

            string uiFont = FirstInstalled("Segoe UI");
            string uiSemibold = FirstInstalled("Segoe UI Semibold", "Segoe UI");
            string iconFont = FirstInstalled("Segoe Fluent Icons", "Segoe MDL2 Assets");
            titleFont = new Font(uiSemibold, 17F);
            nameFont = new Font(uiSemibold, 11.5F);
            subtitleFont = new Font(uiFont, 8.75F);
            glyphFont = new Font(iconFont, S(AvatarSize) * 0.4f, GraphicsUnit.Pixel);
            captionIconFont = new Font(iconFont, S(13), GraphicsUnit.Pixel);
            labelFont = new Font(uiFont, 9F);
            fieldFont = new Font(uiFont, 10F);
            cellGlyphFont = new Font(iconFont, S(15), GraphicsUnit.Pixel);
            pencilFont = new Font(iconFont, S(12), GraphicsUnit.Pixel);

            measure = Graphics.FromImage(measureBitmap);
            measure.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            typographic = (StringFormat)StringFormat.GenericTypographic.Clone();
            typographic.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;

            EnsureHighlight();
            string last = Program.LastChoice();
            int index = Program.Profiles.FindIndex(p => p.Id == last);
            selected = index >= 0 ? index : 0;
            highlight[selected] = 1f;

            animation.Interval = 15;
            animation.Tick += delegate { Animate(); };
            caretTimer.Interval = 530;
            caretTimer.Tick += delegate
            {
                caretOn = !caretOn;
                if (focusField >= 0) Invalidate();
            };
        }

        // ---------- Window chrome and backdrop ----------

        private const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_NCACTIVATE = 0x0086;
        private const int HTCLIENT = 1, HTCAPTION = 2;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34, DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMWCP_ROUND = 2, DWMSBT_TRANSIENTWINDOW = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

        private const int WM_SETICON = 0x0080, ICON_SMALL = 0, ICON_BIG = 1, SM_CXICON = 11, SM_CXSMICON = 49;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        // WinForms gives the window one 32 px icon and lets Windows scale it,
        // which blurs the taskbar button. Render each size Windows asks for.
        private void SetExactIcons()
        {
            try
            {
                IntPtr oldBig = bigIcon, oldSmall = smallIcon;
                using (Bitmap big = Logo.Render(GetSystemMetrics(SM_CXICON)))
                using (Bitmap small = Logo.Render(GetSystemMetrics(SM_CXSMICON)))
                {
                    bigIcon = big.GetHicon();
                    smallIcon = small.GetHicon();
                }
                SendMessage(Handle, WM_SETICON, (IntPtr)ICON_BIG, bigIcon);
                SendMessage(Handle, WM_SETICON, (IntPtr)ICON_SMALL, smallIcon);
                if (oldBig != IntPtr.Zero) DestroyIcon(oldBig);
                if (oldSmall != IntPtr.Zero) DestroyIcon(oldSmall);
            }
            catch (Exception)
            {
                // Keep the icon WinForms set.
            }
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, int rop);

        private const int SRCCOPY = 0x00CC0020;

        private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);

        private const int WS_SYSMENU = 0x00080000;

        protected override CreateParams CreateParams
        {
            get
            {
                // Without WS_SYSMENU, DWM does not draw its own caption buttons
                // under ours (the frame is extended over the whole window).
                CreateParams cp = base.CreateParams;
                cp.Style &= ~WS_SYSMENU;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetExactIcons();
            try
            {
                int value = DWMWCP_ROUND;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int));
                value = theme.IsDark ? 1 : 0;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));

                // Acrylic needs Windows 11 22H2+; otherwise fall back to an opaque background.
                // (The undocumented ACCENT_ENABLE_BLURBEHIND was tried: on build 26300
                // it reports success but renders black, so it is not used.)
                value = DWMSBT_TRANSIENTWINDOW;
                glass = DwmSetWindowAttribute(Handle, DWMWA_SYSTEMBACKDROP_TYPE, ref value, sizeof(int)) == 0;

                // On glass the specular rim we paint is the border.
                value = glass ? DWMWA_COLOR_NONE : ColorTranslator.ToWin32(theme.Border);
                DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref value, sizeof(int));

                var margins = glass
                    ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 }
                    : new Margins { Left = 0, Right = 0, Top = 0, Bottom = 1 };
                DwmExtendFrameIntoClientArea(Handle, ref margins);
            }
            catch (DllNotFoundException)
            {
                glass = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                m.Result = IntPtr.Zero; // the whole window becomes client area
                return;
            }
            if (m.Msg == WM_NCACTIVATE)
            {
                m.LParam = new IntPtr(-1); // do not repaint the hidden caption
            }
            if (m.Msg == WM_NCHITTEST)
            {
                long lp = m.LParam.ToInt64();
                var point = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                m.Result = new IntPtr(IsInteractive(point) ? HTCLIENT : HTCAPTION);
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            active = true;
            Invalidate();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            active = false;
            captionHover = -1;
            Invalidate();
        }

        // ---------- Tiles ----------

        private static List<Profile> Profiles
        {
            get { return Program.Profiles; }
        }

        // The "+" tile follows the profiles until there are MaxProfiles of them.
        private bool HasAddTile
        {
            get { return Profiles.Count < ProfileStore.MaxProfiles; }
        }

        private int AddTileIndex
        {
            get { return HasAddTile ? Profiles.Count : -1; }
        }

        private int TileCount
        {
            get { return Profiles.Count + (HasAddTile ? 1 : 0); }
        }

        private float LogicalWidth
        {
            get
            {
                int n = TileCount;
                return Math.Max(MinWindowWidth, n * TileWidth + (n - 1) * TileGap + 2 * SideMargin);
            }
        }

        // Left edge of the centred 560-wide drawer block.
        private float ContentLeft
        {
            get { return (LogicalWidth - MinWindowWidth) / 2; }
        }

        // What a tile shows: the editor's draft for the tile being edited.
        private Profile TileProfile(int index)
        {
            if (drawerMode == Drawer.Editor && draft != null)
            {
                if (editingNew && index == AddTileIndex) return draft;
                if (!editingNew && index == editIndex) return draft;
            }
            return index < Profiles.Count ? Profiles[index] : null;
        }

        private void EnsureHighlight()
        {
            if (highlight.Length != TileCount)
            {
                var resized = new float[TileCount];
                Array.Copy(highlight, resized, Math.Min(highlight.Length, resized.Length));
                highlight = resized;
            }
            if (selected >= TileCount) selected = TileCount - 1;
            if (selected < 0) selected = 0;
        }

        // After a profile is added or removed: new width, same centre.
        private void ApplyWindowWidth()
        {
            EnsureHighlight();
            int width = (int)Math.Round(S(LogicalWidth));
            if (width != Width)
            {
                int centre = Left + Width / 2;
                Rectangle work = Screen.FromControl(this).WorkingArea;
                Width = width;
                Left = Math.Max(work.Left, Math.Min(work.Right - width, centre - width / 2));
            }
            animation.Start();
            Invalidate();
        }

        // ---------- Geometry ----------

        private float S(float value)
        {
            return value * scale;
        }

        private RectangleF TileRect(int index)
        {
            int count = TileCount;
            float total = count * TileWidth + (count - 1) * TileGap;
            float left = (LogicalWidth - total) / 2 + index * (TileWidth + TileGap);
            return new RectangleF(S(left), S(TileTop), S(TileWidth), S(TileHeight));
        }

        private RectangleF PencilRect(int index)
        {
            RectangleF tile = TileRect(index);
            float size = S(28);
            return new RectangleF(tile.Right - S(10) - size, tile.Y + S(10), size, size);
        }

        private RectangleF CaptionButtonRect(int index)
        {
            float left = LogicalWidth - (CaptionButtonCount - index) * CaptionButtonWidth;
            return new RectangleF(S(left), 0, S(CaptionButtonWidth), S(CaptionButtonHeight));
        }

        // A rectangle in the drawer block: x from the block's left, y from the drawer's top.
        private RectangleF DrawerRect(float x, float y, float width, float height)
        {
            return new RectangleF(S(ContentLeft + x), S(WindowHeight + y), S(width), S(height));
        }

        // Slider i sits in column i / 5, row i % 5 of the settings drawer.
        private RectangleF SliderRowRect(int index)
        {
            float x = DrawerColumns[index / RowsPerColumn];
            float y = DrawerRowsTop + (index % RowsPerColumn) * DrawerRowHeight;
            return DrawerRect(x, y, DrawerColumnWidth, DrawerRowHeight - 4);
        }

        private RectangleF TrackRect(int index)
        {
            RectangleF row = SliderRowRect(index);
            float pad = S(KnobSize) / 2;
            return new RectangleF(row.X + pad, row.Y + S(26) - S(TrackHeight) / 2,
                row.Width - 2 * pad, S(TrackHeight));
        }

        private RectangleF ResetRect()
        {
            return DrawerRect(MinWindowWidth - 32 - 88, 12, 88, 28);
        }

        private int TileAt(Point point)
        {
            for (int i = 0; i < TileCount; i++)
            {
                if (TileRect(i).Contains(point)) return i;
            }
            return -1;
        }

        private bool PencilVisible(int index)
        {
            return index >= 0 && index < Profiles.Count && index == selected &&
                   drawerMode != Drawer.Editor && highlight[index] > 0.5f;
        }

        private int PencilAt(Point point)
        {
            return PencilVisible(selected) && PencilRect(selected).Contains(point) ? selected : -1;
        }

        private int CaptionButtonAt(Point point)
        {
            for (int i = 0; i < CaptionButtonCount; i++)
            {
                if (CaptionButtonRect(i).Contains(point)) return i;
            }
            return -1;
        }

        private int SliderAt(Point point)
        {
            if (drawerMode != Drawer.Settings) return -1;
            for (int i = 0; i < Theme.Settings.Length; i++)
            {
                if (SliderRowRect(i).Contains(point)) return i;
            }
            return -1;
        }

        private bool ResetAt(Point point)
        {
            return drawerMode == Drawer.Settings && ResetRect().Contains(point);
        }

        // The language row at the bottom of the settings drawer: a label and a
        // segmented control with the four languages.
        private RectangleF LanguageBarRect()
        {
            return DrawerRect(140, LanguageRowTop, MinWindowWidth - 32 - 140, 30);
        }

        private int LanguageAt(Point point)
        {
            if (drawerMode != Drawer.Settings) return -1;
            for (int i = 0; i < Lang.Codes.Length; i++)
            {
                if (SegmentRect(LanguageBarRect(), Lang.Codes.Length, i).Contains(point)) return i;
            }
            return -1;
        }

        private static RectangleF SegmentRect(RectangleF bar, int count, int index)
        {
            float width = bar.Width / count;
            return new RectangleF(bar.X + index * width, bar.Y, width, bar.Height);
        }

        // Editor layout (drawer block coordinates).
        private RectangleF FieldRect(int field)
        {
            return DrawerRect(DrawerColumns[field], 68, DrawerColumnWidth, 32);
        }

        private RectangleF SubmitRect()
        {
            return DrawerRect(MinWindowWidth - 32 - 104, 12, 104, 28);
        }

        private RectangleF CancelRect()
        {
            return DrawerRect(MinWindowWidth - 32 - 104 - 8 - 88, 12, 88, 28);
        }

        private RectangleF RemoveRect()
        {
            return DrawerRect(MinWindowWidth - 32 - 170, 228, 170, 30);
        }

        private RectangleF CellRect(int column, int index)
        {
            float x = DrawerColumns[column] + (index % IconColumns) * CellSize;
            float y = 130 + (index / IconColumns) * CellSize;
            return DrawerRect(x, y, CellSize - 4, CellSize - 4);
        }

        private int BaseOptionCount
        {
            get { return Profiles.Count + 1; }
        }

        private RectangleF BaseRect()
        {
            return DrawerRect(32, 228, MinWindowWidth - 64, 30);
        }

        private RectangleF BaseSegmentRect(int index)
        {
            return SegmentRect(BaseRect(), BaseOptionCount, index);
        }

        private int FoundCount
        {
            get { return Math.Min(found.Count, MaxFound); }
        }

        private RectangleF FoundSegmentRect(int index)
        {
            return SegmentRect(BaseRect(), FoundCount, index);
        }

        // "Find existing" / "Back": a small capsule at the right of the label row.
        private RectangleF FindRect()
        {
            float width = TextWidth(Lang.T(attachMode ? "back" : "findExisting"), labelFont) + S(24);
            RectangleF row = DrawerRect(32, 202, MinWindowWidth - 64, 21);
            return new RectangleF(row.Right - width, row.Y, width, row.Height);
        }

        // Uses the draft (a copy of the edited profile), not Profiles[editIndex]:
        // after a removal the drawer is still drawn while it closes.
        private bool RemoveAvailable
        {
            get { return !editingNew && editIndex >= 0 && draft != null && !draft.Builtin; }
        }

        private int EditorHit(Point point)
        {
            if (drawerMode != Drawer.Editor) return HitNone;
            if (SubmitRect().Contains(point)) return HitSubmit;
            if (CancelRect().Contains(point)) return HitCancel;
            if (busy) return HitNone;
            if (FieldRect(0).Contains(point)) return HitName;
            if (FieldRect(1).Contains(point)) return HitSubtitle;
            for (int i = 0; i < ProfileStore.Glyphs.Length; i++)
            {
                if (CellRect(0, i).Contains(point)) return HitIcon + i;
            }
            for (int i = 0; i < ProfileStore.Gradients.GetLength(0); i++)
            {
                if (CellRect(1, i).Contains(point)) return HitColor + i;
            }
            if (editingNew)
            {
                if (FindRect().Contains(point)) return HitFind;
                if (attachMode)
                {
                    for (int i = 0; i < FoundCount; i++)
                    {
                        if (FoundSegmentRect(i).Contains(point)) return HitFound + i;
                    }
                }
                else
                {
                    for (int i = 0; i < BaseOptionCount; i++)
                    {
                        if (BaseSegmentRect(i).Contains(point)) return HitBase + i;
                    }
                }
            }
            else if (RemoveAvailable && RemoveRect().Contains(point))
            {
                return HitRemove;
            }
            return HitNone;
        }

        private bool IsInteractive(Point point)
        {
            return TileAt(point) >= 0 || CaptionButtonAt(point) >= 0 || PencilAt(point) >= 0 ||
                   SliderAt(point) >= 0 || ResetAt(point) || LanguageAt(point) >= 0 ||
                   EditorHit(point) != HitNone;
        }

        // ---------- Mouse ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int slider = SliderAt(e.Location);
            if (slider >= 0)
            {
                sliderDrag = slider;
                Capture = true;
                SetSliderFromX(slider, e.X);
                return;
            }
            if (drawerMode != Drawer.Editor || busy) return;

            int hit = EditorHit(e.Location);
            if (hit == HitName || hit == HitSubtitle)
            {
                int field = hit == HitName ? 0 : 1;
                focusField = field;
                selectAll = false;
                caret[field] = CaretFromX(field, e.X);
                ResetBlink();
            }
            else if (hit >= HitIcon && hit < HitColor)
            {
                draft.Glyph = ProfileStore.Glyphs[hit - HitIcon];
            }
            else if (hit >= HitColor && hit < HitBase)
            {
                draft.GradientFrom = ProfileStore.Gradients[hit - HitColor, 0];
                draft.GradientTo = ProfileStore.Gradients[hit - HitColor, 1];
            }
            else if (hit >= HitBase && hit < HitFound)
            {
                baseChoice = hit - HitBase;
            }
            else if (hit >= HitFound)
            {
                ChooseFound(hit - HitFound);
            }
            else if (hit == HitFind)
            {
                ToggleFind();
            }
            else if (hit == HitNone)
            {
                focusField = -1;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (sliderDrag >= 0)
            {
                SetSliderFromX(sliderDrag, e.X);
                return;
            }

            int button = CaptionButtonAt(e.Location);
            if (button == MaximizeButton) button = -1; // disabled, like a fixed-size window
            int slider = SliderAt(e.Location);
            bool reset = ResetAt(e.Location);
            int language = LanguageAt(e.Location);
            int pencil = PencilAt(e.Location);
            int hit = EditorHit(e.Location);
            if (button != captionHover || slider != sliderHover || reset != resetHover ||
                language != languageHover || pencil != pencilHover || hit != editorHover)
            {
                captionHover = button;
                sliderHover = slider;
                resetHover = reset;
                languageHover = language;
                pencilHover = pencil;
                editorHover = hit;
                Invalidate();
            }

            int tile = TileAt(e.Location);
            bool editing = drawerMode == Drawer.Editor;
            if (tile >= 0 && !editing) SelectTile(tile);
            if (hit == HitName || hit == HitSubtitle) Cursor = Cursors.IBeam;
            else if ((tile >= 0 && !editing) || reset || language >= 0 || pencil >= 0 || hit != HitNone)
                Cursor = Cursors.Hand;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (captionHover != -1 || sliderHover != -1 || resetHover || languageHover != -1 ||
                pencilHover != -1 || editorHover != HitNone)
            {
                captionHover = -1;
                sliderHover = -1;
                resetHover = false;
                languageHover = -1;
                pencilHover = -1;
                editorHover = HitNone;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int slider = SliderAt(e.Location);
            if (slider < 0) return;
            GlassSetting setting = Theme.Settings[slider];
            int step = setting.Pixels ? 1 : 5;
            SetSlider(slider, theme.Get(setting.Key) + (e.Delta > 0 ? step : -step));
            SaveSettings();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button == MouseButtons.Right)
            {
                int target = TileAt(e.Location);
                if (target >= 0 && target < Profiles.Count && drawerMode != Drawer.Editor) OpenEditor(target);
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (sliderDrag >= 0)
            {
                sliderDrag = -1;
                Capture = false;
                SaveSettings();
                Invalidate();
                return;
            }
            if (ResetAt(e.Location))
            {
                theme.ResetGlass();
                settingsDirty = true;
                SaveSettings();
                Invalidate();
                return;
            }
            int language = LanguageAt(e.Location);
            if (language >= 0)
            {
                SetLanguage(language);
                return;
            }

            int hit = EditorHit(e.Location);
            if (hit == HitSubmit)
            {
                Submit();
                return;
            }
            if (hit == HitCancel)
            {
                CloseDrawer();
                return;
            }
            if (hit == HitRemove)
            {
                Remove();
                return;
            }

            int button = CaptionButtonAt(e.Location);
            if (button == SettingsButton)
            {
                ToggleSettings();
                return;
            }
            if (button == CloseButton)
            {
                Close();
                return;
            }
            if (button == MinimizeButton)
            {
                captionHover = -1;
                WindowState = FormWindowState.Minimized;
                return;
            }

            int pencil = PencilAt(e.Location);
            if (pencil >= 0)
            {
                OpenEditor(pencil);
                return;
            }
            if (drawerMode == Drawer.Editor) return; // tiles are a preview while editing
            int tile = TileAt(e.Location);
            if (tile >= 0) Choose(tile);
        }

        // ---------- Keyboard ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (drawerMode == Drawer.Editor) return EditorKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

            switch (keyData)
            {
                case Keys.Left:
                case Keys.Shift | Keys.Tab:
                    SelectTile(Math.Max(0, selected - 1));
                    return true;
                case Keys.Right:
                case Keys.Tab:
                    SelectTile(Math.Min(TileCount - 1, selected + 1));
                    return true;
                case Keys.Enter:
                case Keys.Space:
                    Choose(selected);
                    return true;
                case Keys.Control | Keys.Oemcomma:
                    ToggleSettings();
                    return true;
                case Keys.Control | Keys.N:
                    if (HasAddTile) OpenEditor(-1);
                    return true;
                case Keys.Escape:
                    if (drawerMode != Drawer.None) CloseDrawer();
                    else Close();
                    return true;
            }
            int digit = DigitOf(keyData);
            if (digit >= 1 && digit <= Profiles.Count)
            {
                Choose(digit - 1);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static int DigitOf(Keys keyData)
        {
            if (keyData >= Keys.D1 && keyData <= Keys.D9) return keyData - Keys.D0;
            if (keyData >= Keys.NumPad1 && keyData <= Keys.NumPad9) return keyData - Keys.NumPad0;
            return -1;
        }

        // Keys while the editor is open. Returns false for keys that should
        // become characters (they arrive in OnKeyPress).
        private bool EditorKey(Keys keyData)
        {
            if (busy) return true;
            switch (keyData)
            {
                case Keys.Escape:
                    CloseDrawer();
                    return true;
                case Keys.Enter:
                    Submit();
                    return true;
                case Keys.Tab:
                case Keys.Shift | Keys.Tab:
                    focusField = focusField == 0 ? 1 : 0;
                    caret[focusField] = FieldText(focusField).Length;
                    selectAll = false;
                    ResetBlink();
                    Invalidate();
                    return true;
                case Keys.Control | Keys.Oemcomma:
                    ToggleSettings();
                    return true;
            }
            if (focusField < 0)
            {
                // Nothing to type into: keep the picker keys from launching anything.
                return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Space || DigitOf(keyData) > 0;
            }

            string text = FieldText(focusField);
            int pos = caret[focusField];
            switch (keyData)
            {
                case Keys.Left:
                    pos = selectAll ? 0 : Math.Max(0, pos - 1);
                    break;
                case Keys.Right:
                    pos = selectAll ? text.Length : Math.Min(text.Length, pos + 1);
                    break;
                case Keys.Home:
                    pos = 0;
                    break;
                case Keys.End:
                    pos = text.Length;
                    break;
                case Keys.Back:
                    if (selectAll) { text = ""; pos = 0; }
                    else if (pos > 0) { text = text.Remove(pos - 1, 1); pos--; }
                    break;
                case Keys.Delete:
                    if (selectAll) { text = ""; pos = 0; }
                    else if (pos < text.Length) text = text.Remove(pos, 1);
                    break;
                case Keys.Control | Keys.A:
                    selectAll = text.Length > 0;
                    ResetBlink();
                    Invalidate();
                    return true;
                case Keys.Control | Keys.C:
                case Keys.Control | Keys.X:
                    if (text.Length > 0) Clipboard.SetText(text);
                    if (keyData == (Keys.Control | Keys.X)) { text = ""; pos = 0; }
                    break;
                case Keys.Control | Keys.V:
                    InsertText(Clipboard.ContainsText() ? Clipboard.GetText() : "");
                    return true;
                default:
                    return false;
            }
            selectAll = false;
            SetFieldText(focusField, text);
            caret[focusField] = pos;
            editorError = null;
            ResetBlink();
            Invalidate();
            return true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (drawerMode != Drawer.Editor || focusField < 0 || busy) return;
            if (char.IsControl(e.KeyChar)) return;
            InsertText(e.KeyChar.ToString());
            e.Handled = true;
        }

        private void InsertText(string value)
        {
            if (focusField < 0) return;
            var clean = new StringBuilder();
            foreach (char ch in value)
            {
                if (!char.IsControl(ch)) clean.Append(ch);
            }
            string text = FieldText(focusField);
            int pos = caret[focusField];
            if (selectAll)
            {
                text = "";
                pos = 0;
                selectAll = false;
            }
            int max = focusField == 0 ? NameMax : SubtitleMax;
            string insert = clean.ToString();
            if (text.Length + insert.Length > max) insert = insert.Substring(0, Math.Max(0, max - text.Length));
            SetFieldText(focusField, text.Insert(pos, insert));
            caret[focusField] = pos + insert.Length;
            editorError = null;
            ResetBlink();
            Invalidate();
        }

        private string FieldText(int field)
        {
            return field == 0 ? draft.Name : draft.Subtitle;
        }

        private void SetFieldText(int field, string text)
        {
            if (field == 0) draft.Name = text;
            else draft.Subtitle = text;
        }

        private void ResetBlink()
        {
            caretOn = true;
            caretTimer.Stop();
            caretTimer.Start();
        }

        private float TextWidth(string text, Font font)
        {
            if (text.Length == 0) return 0;
            return measure.MeasureString(text, font, PointF.Empty, typographic).Width;
        }

        private int CaretFromX(int field, int x)
        {
            string text = FieldText(field);
            RectangleF inner = FieldInner(field);
            float offset = x - inner.X + FieldScroll(field);
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i <= text.Length; i++)
            {
                float distance = Math.Abs(TextWidth(text.Substring(0, i), fieldFont) - offset);
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }
            return best;
        }

        private RectangleF FieldInner(int field)
        {
            RectangleF rect = FieldRect(field);
            rect.Inflate(-S(10), 0);
            return rect;
        }

        // Horizontal scroll that keeps the caret inside the field.
        private float FieldScroll(int field)
        {
            float caretX = TextWidth(FieldText(field).Substring(0, caret[field]), fieldFont);
            return Math.Max(0, caretX - FieldInner(field).Width + S(2));
        }

        // ---------- Selection, launching, animation ----------

        private void SelectTile(int index)
        {
            if (index == selected || index < 0 || index >= TileCount) return;
            selected = index;
            animation.Start();
        }

        private void Animate()
        {
            bool moving = false;
            for (int i = 0; i < highlight.Length; i++)
            {
                float target = i == selected ? 1f : 0f;
                float next = highlight[i] + (target - highlight[i]) * 0.22f;
                if (Math.Abs(target - next) < 0.01f) next = target;
                else moving = true;
                highlight[i] = next;
            }

            float drawerTarget = DrawerHeightOf(drawerMode);
            if (drawerPx != drawerTarget)
            {
                float next = drawerPx + (drawerTarget - drawerPx) * 0.28f;
                if (Math.Abs(drawerTarget - next) < 0.5f) next = drawerTarget;
                else moving = true;
                drawerPx = next;
                if (drawerPx == 0) drawerContent = Drawer.None;
                Height = (int)Math.Round(S(WindowHeight + drawerPx));
            }

            if (!moving) animation.Stop();
            Invalidate();
        }

        private static float DrawerHeightOf(Drawer mode)
        {
            if (mode == Drawer.Settings) return SettingsDrawerHeight;
            if (mode == Drawer.Editor) return EditorDrawerHeight;
            return 0;
        }

        private void Choose(int index)
        {
            if (index == AddTileIndex)
            {
                OpenEditor(-1);
                return;
            }
            if (index < 0 || index >= Profiles.Count) return;
            try
            {
                Program.Launch(Profiles[index], passArgs);
                Close();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, Lang.T("errLaunch") + error.Message, "VS Code",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- Drawers ----------

        private void OpenDrawer(Drawer mode)
        {
            if (drawerMode == Drawer.Settings && mode != Drawer.Settings) SaveSettings();
            drawerMode = mode;
            drawerContent = mode;
            sliderHover = -1;
            resetHover = false;
            languageHover = -1;
            editorHover = HitNone;

            // Grow downwards; move up first if the full height would not fit.
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int full = (int)Math.Round(S(WindowHeight + DrawerHeightOf(mode)));
            if (Top + full > work.Bottom) Top = Math.Max(work.Top, work.Bottom - full);
            animation.Start();
            Invalidate();
        }

        private void CloseDrawer()
        {
            if (busy) return;
            if (drawerMode == Drawer.Settings) SaveSettings();
            drawerMode = Drawer.None;
            focusField = -1;
            caretTimer.Stop();
            sliderHover = -1;
            resetHover = false;
            languageHover = -1;
            editorHover = HitNone;
            animation.Start();
            Invalidate();
        }

        private void ToggleSettings()
        {
            if (busy) return;
            if (drawerMode == Drawer.Settings) CloseDrawer();
            else
            {
                focusField = -1;
                caretTimer.Stop();
                OpenDrawer(Drawer.Settings);
            }
        }

        private void SetSliderFromX(int index, int x)
        {
            RectangleF track = TrackRect(index);
            float t = Math.Max(0f, Math.Min(1f, (x - track.X) / track.Width));
            SetSlider(index, (int)Math.Round(t * Theme.Settings[index].Max));
        }

        private void SetSlider(int index, int value)
        {
            GlassSetting setting = Theme.Settings[index];
            value = Math.Max(0, Math.Min(setting.Max, value));
            if (value == theme.Get(setting.Key)) return;
            theme.Set(setting.Key, value);
            settingsDirty = true;
            Invalidate();
        }

        private void SaveSettings()
        {
            if (!settingsDirty) return;
            theme.SaveGlass();
            settingsDirty = false;
        }

        // Every label is looked up while painting, so a repaint is enough.
        private void SetLanguage(int index)
        {
            if (index == Lang.Current) return;
            SaveSettings(); // write pending glass values before settings.ini is rewritten
            Lang.Current = index;
            Lang.Save();
            Lang.LocalizeBuiltins(Profiles);
            Invalidate();
        }

        // ---------- Profile editor ----------

        // index = -1 creates a new profile.
        private void OpenEditor(int index)
        {
            if (busy) return;
            if (index < 0 && !HasAddTile) return;
            editingNew = index < 0;
            editIndex = index;
            if (editingNew)
            {
                draft = new Profile { Name = "", Subtitle = "", Glyph = "\uE821" };
                int gradient = FreeGradient();
                draft.GradientFrom = ProfileStore.Gradients[gradient, 0];
                draft.GradientTo = ProfileStore.Gradients[gradient, 1];
                baseChoice = Profiles.Count > 0 ? 1 : 0; // a copy of the first profile
            }
            else
            {
                draft = Profiles[index].Clone();
            }
            focusField = 0;
            caret[0] = draft.Name.Length;
            caret[1] = draft.Subtitle.Length;
            selectAll = false;
            removeArmed = false;
            editorError = null;
            attachMode = false;
            found.Clear();
            foundChoice = -1;
            autoName = null;
            selected = editingNew ? AddTileIndex : index;
            ResetBlink();
            OpenDrawer(Drawer.Editor);
        }

        // "Find existing" scans for unused folders (only when clicked); "Back"
        // returns to the base choice.
        private void ToggleFind()
        {
            editorError = null;
            if (attachMode)
            {
                attachMode = false;
                if (autoName != null && draft.Name == autoName) SetDraftName("");
                autoName = null;
                return;
            }
            attachMode = true;
            found = ProfileStore.FindUnused(Profiles);
            foundChoice = -1;
            if (FoundCount > 0) ChooseFound(0);
        }

        private void ChooseFound(int index)
        {
            if (index < 0 || index >= FoundCount) return;
            foundChoice = index;
            editorError = null;
            // Fill in the folder's name unless the user typed one.
            if (draft.Name.Trim().Length == 0 || draft.Name == autoName)
            {
                string name = ProfileStore.NameFromFolder(found[index]);
                if (name.Length > NameMax) name = name.Substring(0, NameMax);
                SetDraftName(name);
                autoName = name;
            }
        }

        private void SetDraftName(string name)
        {
            draft.Name = name;
            caret[0] = name.Length;
            selectAll = false;
        }

        // The first colour no profile uses yet.
        private int FreeGradient()
        {
            int count = ProfileStore.Gradients.GetLength(0);
            for (int i = 0; i < count; i++)
            {
                Color from = ProfileStore.Gradients[i, 0];
                if (!Profiles.Exists(p => p.GradientFrom.ToArgb() == from.ToArgb())) return i;
            }
            return Profiles.Count % count;
        }

        private void Submit()
        {
            if (busy || draft == null) return;
            string name = draft.Name.Trim();
            if (name.Length == 0)
            {
                editorError = Lang.T("errName");
                focusField = 0;
                ResetBlink();
                Invalidate();
                return;
            }
            draft.Name = name;
            draft.Subtitle = draft.Subtitle.Trim();

            if (!editingNew)
            {
                Profile target = Profiles[editIndex];
                string oldName = target.Name;
                target.Name = draft.Name;
                target.Subtitle = draft.Subtitle;
                target.Glyph = draft.Glyph;
                target.GradientFrom = draft.GradientFrom;
                target.GradientTo = draft.GradientTo;
                if (!target.Builtin && oldName != target.Name)
                {
                    // Keep the VS Code window title and the Start Menu shortcut in step.
                    try
                    {
                        ProfileStore.SetWindowTitle(Path.Combine(target.UserDir, "settings.json"), target.Name);
                    }
                    catch (Exception)
                    {
                    }
                    if (target.Shortcut != null)
                    {
                        try
                        {
                            ProfileStore.DeleteShortcut(target.Shortcut);
                        }
                        catch (Exception)
                        {
                        }
                        try
                        {
                            target.Shortcut = ProfileStore.CreateShortcut(target);
                        }
                        catch (Exception)
                        {
                            target.Shortcut = null; // do not keep the name of a deleted file
                        }
                    }
                }
                if (!ProfileStore.Save(Profiles))
                {
                    editorError = Lang.T("errSave");
                    Invalidate();
                    return;
                }
                CloseDrawer();
                return;
            }

            if (attachMode)
            {
                if (foundChoice < 0 || foundChoice >= FoundCount)
                {
                    editorError = Lang.T("errPick");
                    Invalidate();
                    return;
                }
                Profile attached = draft.Clone();
                ProfileStore.Attach(attached, found[foundChoice], Profiles);
                FinishCreate(attached, null); // nothing to copy
                return;
            }

            Profile created = draft.Clone();
            ProfileStore.AssignRoot(created, Profiles);
            Profile source = baseChoice > 0 && baseChoice <= Profiles.Count ? Profiles[baseChoice - 1] : null;
            busy = true;
            busyProgress = 0;
            editorError = null;
            focusField = -1;
            caretTimer.Stop();
            Invalidate();

            var worker = new Thread(() =>
            {
                string error = null;
                try
                {
                    ProfileStore.CreateFiles(created, source, fraction =>
                        BeginInvoke((Action)(() =>
                        {
                            busyProgress = fraction;
                            Invalidate();
                        })));
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                BeginInvoke((Action)(() => FinishCreate(created, error)));
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void FinishCreate(Profile created, string error)
        {
            busy = false;
            if (error != null)
            {
                editorError = Lang.T("errCreate") + error;
                Invalidate();
                return;
            }
            try
            {
                created.Shortcut = ProfileStore.CreateShortcut(created);
            }
            catch (Exception)
            {
                created.Shortcut = null; // the profile works without it
            }
            Profiles.Add(created);
            ProfileStore.Save(Profiles);
            selected = Profiles.Count - 1;
            CloseDrawer();
            ApplyWindowWidth();
            for (int i = 0; i < highlight.Length; i++) highlight[i] = i == selected ? 1f : 0f;
        }

        // Two clicks: the first arms the button. The profile's folders stay on disk.
        private void Remove()
        {
            if (!RemoveAvailable) return;
            if (!removeArmed)
            {
                removeArmed = true;
                Invalidate();
                return;
            }
            Profile target = Profiles[editIndex];
            try
            {
                ProfileStore.DeleteShortcut(target.Shortcut);
            }
            catch (Exception)
            {
            }
            Profiles.RemoveAt(editIndex);
            ProfileStore.Save(Profiles);
            selected = Math.Max(0, editIndex - 1);
            editIndex = -1; // the drawer closes with nothing left to point at
            CloseDrawer();
            ApplyWindowWidth();
            for (int i = 0; i < highlight.Length; i++) highlight[i] = i == selected ? 1f : 0f;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) e.Cancel = true; // do not leave a half-copied profile behind
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveSettings();
            base.OnFormClosed(e);
        }

        // ---------- Painting ----------

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Everything is painted in OnPaint.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int width = ClientSize.Width, height = ClientSize.Height;
            if (width <= 0 || height <= 0) return;

            // Render with per-pixel alpha, then copy the premultiplied pixels to the
            // window so the Acrylic backdrop shows through transparent areas.
            using (var frame = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(frame))
                {
                    g.Clear(Color.Transparent);
                    Render(g, new Rectangle(0, 0, width, height));
                }

                IntPtr target = e.Graphics.GetHdc();
                IntPtr memory = CreateCompatibleDC(target);
                IntPtr bitmap = frame.GetHbitmap(Color.FromArgb(0));
                IntPtr previous = SelectObject(memory, bitmap);
                BitBlt(target, 0, 0, width, height, memory, 0, 0, SRCCOPY);
                SelectObject(memory, previous);
                DeleteObject(bitmap);
                DeleteDC(memory);
                e.Graphics.ReleaseHdc(target);
            }
        }

        private void Render(Graphics g, Rectangle bounds)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            // Grayscale anti-aliasing: ClearType does not work on transparent pixels.
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (glass)
            {
                DrawGlass(g, bounds);
            }
            else
            {
                using (var background = new LinearGradientBrush(bounds, theme.BackgroundTop,
                    theme.BackgroundBottom, LinearGradientMode.Vertical))
                {
                    g.FillRectangle(background, bounds);
                }
            }

            DrawCaptionButtons(g);

            // No logo above the title (the user removed it); the title sits
            // in the middle of the space above the tiles.
            DrawCentered(g, Lang.T("title"), titleFont, theme.Text, 0, bounds.Width, S(TitleTop));

            for (int i = 0; i < TileCount; i++)
            {
                DrawTile(g, i);
            }

            if (drawerPx > 0)
            {
                using (var divider = new Pen(theme.IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0), 1f))
                {
                    float top = S(WindowHeight);
                    g.DrawLine(divider, S(24), top + 0.5f, S(LogicalWidth - 24), top + 0.5f);
                }
                if (drawerContent == Drawer.Settings) DrawSettingsDrawer(g);
                else if (drawerContent == Drawer.Editor && draft != null) DrawEditor(g);
            }
        }

        // ---------- Liquid glass ----------

        private const float WindowRadius = 8; // the Windows 11 rounded corner

        private void DrawGlass(Graphics g, Rectangle bounds)
        {
            // 1. Tint: barely there at the top, a little denser at the bottom.
            using (var tint = new LinearGradientBrush(bounds, theme.GlassTop, theme.GlassBottom,
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(tint, bounds);
            }

            // 2. Sheen across the top of the window, as light catches the glass.
            var sheenArea = new RectangleF(0, 0, bounds.Width, S(WindowHeight) * 0.5f);
            using (var sheen = new LinearGradientBrush(new RectangleF(0, -1, bounds.Width, sheenArea.Height + 2),
                Color.FromArgb(theme.Sheen, 255, 255, 255), Color.FromArgb(0, 255, 255, 255),
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(sheen, sheenArea);
            }

            // 3. Edge glow: light bends at the rim of the "lens".
            float radius = S(WindowRadius);
            int band = (int)Math.Ceiling(S(theme.EdgeWidth));
            for (int k = 0; k < band; k++)
            {
                float fade = 1f - (float)k / band;
                int alpha = (int)(theme.EdgeGlow * fade * fade * fade);
                if (alpha <= 0) continue;
                var ring = new RectangleF(k + 0.5f, k + 0.5f, bounds.Width - 2 * k - 1, bounds.Height - 2 * k - 1);
                using (GraphicsPath path = RoundedRect(ring, Math.Max(1f, radius - k)))
                using (var pen = new Pen(Color.FromArgb(alpha, 255, 255, 255), 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            // 4. Specular rim.
            var rim = new RectangleF(0.5f, 0.5f, bounds.Width - 1, bounds.Height - 1);
            DrawSpecularRim(g, rim, radius, theme.RimLight, theme.RimGlint, S(1));
        }

        // A hairline that is brightest at the top left, fades along the sides
        // and catches a second, weaker glint at the bottom right.
        private static void DrawSpecularRim(Graphics g, RectangleF rect, float radius,
            int light, int glint, float width)
        {
            if (light <= 0 && glint <= 0) return;
            RectangleF area = rect;
            area.Inflate(2, 2);
            using (var brush = new LinearGradientBrush(area, Color.White, Color.White, 55f))
            {
                var blend = new ColorBlend(5);
                blend.Colors = new[]
                {
                    Color.FromArgb(light, 255, 255, 255),
                    Color.FromArgb(light * 45 / 100, 255, 255, 255),
                    Color.FromArgb(light * 8 / 100, 255, 255, 255),
                    Color.FromArgb(glint * 30 / 100, 255, 255, 255),
                    Color.FromArgb(glint, 255, 255, 255)
                };
                blend.Positions = new[] { 0f, 0.22f, 0.5f, 0.8f, 1f };
                brush.InterpolationColors = blend;
                using (var pen = new Pen(brush, width))
                using (GraphicsPath path = RoundedRect(rect, radius))
                {
                    g.DrawPath(pen, path);
                }
            }
        }

        // A small piece of glass: a translucent rounded fill with its own rim.
        private void DrawGlassCapsule(Graphics g, RectangleF rect, float radius, bool hot)
        {
            int fill = theme.IsDark ? (hot ? 46 : 26) : (hot ? 170 : 110);
            using (GraphicsPath shape = RoundedRect(rect, radius))
            using (var brush = new SolidBrush(Color.FromArgb(fill, 255, 255, 255)))
            {
                g.FillPath(brush, shape);
            }
            RectangleF rim = rect;
            rim.Inflate(-0.5f, -0.5f);
            DrawSpecularRim(g, rim, Math.Max(1f, radius - 0.5f), theme.TileRim, theme.TileRim / 2, S(1));
        }

        // ---------- Caption buttons ----------

        private void DrawCaptionButtons(Graphics g)
        {
            for (int i = 0; i < CaptionButtonCount; i++)
            {
                RectangleF rect = CaptionButtonRect(i);
                bool hover = i == captionHover;
                bool pressed = i == SettingsButton && drawerMode == Drawer.Settings; // lit while open
                if (hover || pressed)
                {
                    using (var brush = new SolidBrush(i == CloseButton ? CloseHover : theme.CaptionHover))
                    {
                        g.FillRectangle(brush, rect);
                    }
                }

                Color glyph;
                if (i == MaximizeButton) glyph = theme.Disabled;
                else if (hover && i == CloseButton) glyph = Color.White;
                else if (!active) glyph = theme.Secondary;
                else glyph = theme.Text;

                DrawCaptionGlyph(g, i, rect, glyph);
            }
        }

        // The glyphs are drawn as 1 px lines snapped to whole pixels, like the
        // native caption buttons; font glyphs come out blurred and off-centre.
        private void DrawCaptionGlyph(Graphics g, int button, RectangleF rect, Color color)
        {
            if (button == SettingsButton)
            {
                // A gear is too detailed for lines; the icon font draws it well enough.
                using (var brush = new SolidBrush(color))
                using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("\uE713", captionIconFont, brush, rect, centred);
                }
                return;
            }

            int size = (int)Math.Round(S(CaptionGlyphSize));
            int stroke = Math.Max(1, (int)Math.Round(S(1)));
            int x = (int)Math.Round(rect.X + (rect.Width - size) / 2);
            int y = (int)Math.Round(rect.Y + (rect.Height - size) / 2);

            SmoothingMode smoothing = g.SmoothingMode;
            PixelOffsetMode offset = g.PixelOffsetMode;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (var brush = new SolidBrush(color))
            {
                if (button == MinimizeButton)
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.FillRectangle(brush, x, y + size / 2, size, stroke);
                }
                else if (button == MaximizeButton)
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.FillRectangle(brush, x, y, size, stroke);
                    g.FillRectangle(brush, x, y + size - stroke, size, stroke);
                    g.FillRectangle(brush, x, y, stroke, size);
                    g.FillRectangle(brush, x + size - stroke, y, stroke, size);
                }
                else
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var pen = new Pen(color, stroke))
                    {
                        // Through pixel centres, so each diagonal step is one crisp pixel.
                        float a = 0.5f, b = size - 0.5f;
                        g.DrawLine(pen, x + a, y + a, x + b, y + b);
                        g.DrawLine(pen, x + b, y + a, x + a, y + b);
                    }
                }
            }
            g.SmoothingMode = smoothing;
            g.PixelOffsetMode = offset;
        }

        // ---------- Tiles painting ----------

        private void DrawTile(Graphics g, int index)
        {
            Profile profile = TileProfile(index);
            RectangleF tile = TileRect(index);
            float t = index < highlight.Length ? highlight[index] : 0f;

            if (t > 0.01f)
            {
                // The selection is a smaller piece of glass: a fill, a sheen on
                // its upper half and its own specular rim.
                float radius = S(18);
                using (GraphicsPath shape = RoundedRect(tile, radius))
                {
                    using (var brush = new SolidBrush(Color.FromArgb((int)(theme.TileSelected.A * t), theme.TileSelected)))
                    {
                        g.FillPath(brush, shape);
                    }
                    var upper = new RectangleF(tile.X, tile.Y - 1, tile.Width, tile.Height * 0.55f + 1);
                    using (var sheen = new LinearGradientBrush(upper,
                        Color.FromArgb((int)(theme.Sheen * 0.8f * t), 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    {
                        Region clip = g.Clip;
                        g.SetClip(shape, CombineMode.Intersect);
                        g.FillRectangle(sheen, upper);
                        g.Clip = clip;
                        clip.Dispose();
                    }
                }
                RectangleF rim = tile;
                rim.Inflate(-0.5f, -0.5f);
                DrawSpecularRim(g, rim, radius, (int)(theme.TileRim * t), (int)(theme.TileRim * 0.5f * t), S(1));
            }

            float size = S(AvatarSize) * (1f + 0.04f * t);
            float cx = tile.X + tile.Width / 2, cy = tile.Y + S(66);
            var avatar = new RectangleF(cx - size / 2, cy - size / 2, size, size);

            if (profile == null) DrawAddAvatar(g, avatar);
            else DrawAvatar(g, avatar, profile, glyphFont, true);

            if (t > 0.01f)
            {
                RectangleF ring = avatar;
                ring.Inflate(S(5), S(5));
                using (var pen = new Pen(Color.FromArgb((int)(255 * t), theme.Accent), S(2.5f)))
                {
                    g.DrawEllipse(pen, ring);
                }
            }

            float textTop = tile.Y + S(66) + S(AvatarSize) / 2 + S(16);
            string name, subtitle;
            if (profile == null)
            {
                name = Lang.T("newProfile");
                subtitle = "Ctrl+N";
            }
            else
            {
                name = profile.Name.Length > 0 ? profile.Name : Lang.T("untitled");
                subtitle = profile.Subtitle;
            }
            DrawCentered(g, name, nameFont, profile != null && profile.Name.Length == 0 ? theme.Secondary : theme.Text,
                tile.X, tile.Width, textTop);
            DrawCentered(g, subtitle, subtitleFont, theme.Secondary, tile.X, tile.Width, textTop + S(23));

            if (PencilVisible(index)) DrawPencil(g, index);
        }

        private void DrawAvatar(Graphics g, RectangleF avatar, Profile profile, Font font, bool shadow)
        {
            if (shadow)
            {
                // Soft shadow: stacked translucent ellipses.
                for (int k = 6; k >= 1; k--)
                {
                    RectangleF blur = avatar;
                    blur.Inflate(S(k * 0.9f), S(k * 0.9f));
                    blur.Offset(0, S(6));
                    using (var brush = new SolidBrush(theme.AvatarShadow))
                    {
                        g.FillEllipse(brush, blur);
                    }
                }
            }

            using (var gradient = new LinearGradientBrush(avatar, profile.GradientFrom, profile.GradientTo, 45f))
            {
                g.FillEllipse(gradient, avatar);
            }
            using (var gloss = new Pen(Color.FromArgb(60, 255, 255, 255), S(1f)))
            {
                RectangleF inner = avatar;
                inner.Inflate(-S(0.5f), -S(0.5f));
                g.DrawEllipse(gloss, inner);
            }

            using (var white = new SolidBrush(Color.White))
            using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(profile.Glyph, font, white, avatar, centred);
            }
        }

        // The "+" avatar: a clear glass disc with a dashed rim and a plus.
        private void DrawAddAvatar(Graphics g, RectangleF avatar)
        {
            using (var brush = new SolidBrush(theme.IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(110, 255, 255, 255)))
            {
                g.FillEllipse(brush, avatar);
            }
            RectangleF rim = avatar;
            rim.Inflate(-S(1), -S(1));
            using (var dashed = new Pen(Color.FromArgb(120, theme.Text), S(1.5f)))
            {
                dashed.DashPattern = new[] { 3f, 3f };
                g.DrawEllipse(dashed, rim);
            }
            float arm = avatar.Width * 0.17f;
            float cx = avatar.X + avatar.Width / 2, cy = avatar.Y + avatar.Height / 2;
            using (var plus = new Pen(Color.FromArgb(210, theme.Text), S(2.5f)))
            {
                plus.StartCap = LineCap.Round;
                plus.EndCap = LineCap.Round;
                g.DrawLine(plus, cx - arm, cy, cx + arm, cy);
                g.DrawLine(plus, cx, cy - arm, cx, cy + arm);
            }
        }

        private void DrawPencil(Graphics g, int index)
        {
            RectangleF rect = PencilRect(index);
            DrawGlassCapsule(g, rect, rect.Height / 2, pencilHover == index);
            using (var brush = new SolidBrush(theme.Text))
            using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("\uE70F", pencilFont, brush, rect, centred);
            }
        }

        // ---------- Settings drawer painting ----------

        private void DrawSettingsDrawer(Graphics g)
        {
            DrawText(g, Lang.T("glass"), nameFont, theme.Text, DrawerRect(32, 12, 240, 28),
                StringAlignment.Near, StringAlignment.Center);

            // "Reset" is a small glass capsule; an accent-coloured link vanished
            // over blue backgrounds.
            RectangleF reset = ResetRect();
            DrawGlassCapsule(g, reset, reset.Height / 2, resetHover);
            DrawText(g, Lang.T("reset"), labelFont, theme.Text, reset, StringAlignment.Center, StringAlignment.Center);

            // Language: a label and a segmented control under the sliders.
            DrawText(g, Lang.T("language"), labelFont, theme.Text, DrawerRect(32, LanguageRowTop, 100, 30),
                StringAlignment.Near, StringAlignment.Center);
            DrawSegmented(g, LanguageBarRect(), Lang.Names, Lang.Current, languageHover);

            for (int i = 0; i < Theme.Settings.Length; i++)
            {
                GlassSetting setting = Theme.Settings[i];
                int value = theme.Get(setting.Key);
                RectangleF row = SliderRowRect(i);
                var labelRow = new RectangleF(row.X, row.Y, row.Width, S(18));
                DrawText(g, setting.Label, labelFont, theme.Text, labelRow, StringAlignment.Near, StringAlignment.Near);
                DrawText(g, setting.Format(value), labelFont, theme.Secondary, labelRow, StringAlignment.Far, StringAlignment.Near);
                DrawTrack(g, TrackRect(i), (float)value / setting.Max);
                DrawKnob(g, TrackRect(i), (float)value / setting.Max, i == sliderHover || i == sliderDrag);
            }
        }

        // An Apple-style track: thin and rounded, filled with the accent colour up to t.
        private void DrawTrack(Graphics g, RectangleF track, float t)
        {
            float r = track.Height / 2;
            using (GraphicsPath rail = RoundedRect(track, r))
            using (var brush = new SolidBrush(theme.IsDark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0)))
            {
                g.FillPath(brush, rail);
            }
            if (t <= 0) return;
            var filled = new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * t), track.Height);
            using (GraphicsPath fill = RoundedRect(filled, r))
            using (var brush = new SolidBrush(theme.Accent))
            {
                g.FillPath(brush, fill);
            }
        }

        // A white knob with a soft shadow.
        private void DrawKnob(Graphics g, RectangleF track, float t, bool hot)
        {
            float size = S(KnobSize) * (hot ? 1.12f : 1f);
            float knobX = track.X + track.Width * t;
            float cy = track.Y + track.Height / 2;
            var knob = new RectangleF(knobX - size / 2, cy - size / 2, size, size);
            for (int k = 3; k >= 1; k--)
            {
                RectangleF shadow = knob;
                shadow.Inflate(S(k * 0.6f), S(k * 0.6f));
                shadow.Offset(0, S(1));
                using (var brush = new SolidBrush(Color.FromArgb(theme.IsDark ? 30 : 16, 0, 0, 0)))
                {
                    g.FillEllipse(brush, shadow);
                }
            }
            using (var white = new SolidBrush(Color.White))
            {
                g.FillEllipse(white, knob);
            }
            using (var edge = new Pen(Color.FromArgb(28, 0, 0, 0), 1f))
            {
                RectangleF inner = knob;
                inner.Inflate(-0.5f, -0.5f);
                g.DrawEllipse(edge, inner);
            }
        }

        // ---------- Profile editor painting ----------

        private void DrawEditor(Graphics g)
        {
            DrawText(g, Lang.T(editingNew ? "newProfile" : "editProfile"), nameFont, theme.Text,
                DrawerRect(32, 12, 260, 28), StringAlignment.Near, StringAlignment.Center);

            // Buttons: Cancel (glass) and Create / Save (accent).
            RectangleF cancel = CancelRect();
            DrawGlassCapsule(g, cancel, cancel.Height / 2, editorHover == HitCancel && !busy);
            DrawText(g, Lang.T("cancel"), labelFont, busy ? theme.Secondary : theme.Text, cancel,
                StringAlignment.Center, StringAlignment.Center);

            RectangleF submit = SubmitRect();
            bool canSubmit = !busy && draft.Name.Trim().Length > 0;
            int alpha = canSubmit ? (editorHover == HitSubmit ? 255 : 230) : 110;
            using (GraphicsPath shape = RoundedRect(submit, submit.Height / 2))
            using (var brush = new SolidBrush(Color.FromArgb(alpha, theme.Accent)))
            {
                g.FillPath(brush, shape);
            }
            using (var white = new SolidBrush(Color.FromArgb(canSubmit ? 255 : 170, 255, 255, 255)))
            using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(Lang.T(!editingNew ? "save" : attachMode ? "attach" : "create"), labelFont, white, submit, centred);
            }

            // Text fields.
            DrawText(g, Lang.T("name"), labelFont, theme.Secondary, DrawerRect(DrawerColumns[0], 48, DrawerColumnWidth, 18),
                StringAlignment.Near, StringAlignment.Near);
            DrawText(g, Lang.T("subtitle"), labelFont, theme.Secondary, DrawerRect(DrawerColumns[1], 48, DrawerColumnWidth, 18),
                StringAlignment.Near, StringAlignment.Near);
            DrawField(g, 0, Lang.T("namePlaceholder"));
            DrawField(g, 1, Lang.T("subtitlePlaceholder"));

            // Icon and colour grids.
            DrawText(g, Lang.T("icon"), labelFont, theme.Secondary, DrawerRect(DrawerColumns[0], 110, DrawerColumnWidth, 18),
                StringAlignment.Near, StringAlignment.Near);
            DrawText(g, Lang.T("color"), labelFont, theme.Secondary, DrawerRect(DrawerColumns[1], 110, DrawerColumnWidth, 18),
                StringAlignment.Near, StringAlignment.Near);
            for (int i = 0; i < ProfileStore.Glyphs.Length; i++) DrawIconCell(g, i);
            for (int i = 0; i < ProfileStore.Gradients.GetLength(0); i++) DrawColorCell(g, i);

            // Bottom row: base (new), folder and remove (edit), progress (copying).
            // An error takes the place of the row's label: drawn next to the long
            // "base" hint, the two overlapped.
            RectangleF labelRow = DrawerRect(32, 208, MinWindowWidth - 64, 18);
            if (busy)
            {
                string percent = ((int)Math.Round(busyProgress * 100)).ToString();
                DrawText(g, string.Format(Lang.T("copying"), percent), labelFont, theme.Text,
                    labelRow, StringAlignment.Near, StringAlignment.Near);
                RectangleF bar = BaseRect();
                var track = new RectangleF(bar.X, bar.Y + bar.Height / 2 - S(3), bar.Width, S(6));
                DrawTrack(g, track, busyProgress);
            }
            else if (editingNew)
            {
                RectangleF find = FindRect();
                DrawGlassCapsule(g, find, find.Height / 2, editorHover == HitFind);
                DrawText(g, Lang.T(attachMode ? "back" : "findExisting"), labelFont, theme.Text, find,
                    StringAlignment.Center, StringAlignment.Center);
                labelRow.Width = find.X - S(12) - labelRow.X;
                DrawRowLabel(g, Lang.T(attachMode ? "attachHint" : "baseHint"), labelRow);
                if (attachMode) DrawFoundChoice(g);
                else DrawBaseChoice(g);
            }
            else
            {
                string where = draft.Root == null ? Lang.T("defaultInstall") : draft.Root;
                DrawRowLabel(g, Lang.T("folder"), labelRow);
                DrawText(g, where, labelFont, theme.Text, DrawerRect(32, 228, RemoveAvailable ? 310 : 496, 30),
                    StringAlignment.Near, StringAlignment.Center);
                if (RemoveAvailable) DrawRemoveButton(g);
            }
        }

        private void DrawRowLabel(Graphics g, string label, RectangleF rect)
        {
            if (editorError != null)
                DrawText(g, editorError, labelFont, Danger, rect, StringAlignment.Near, StringAlignment.Near);
            else
                DrawText(g, label, labelFont, theme.Secondary, rect, StringAlignment.Near, StringAlignment.Near);
        }

        private void DrawField(Graphics g, int field, string placeholder)
        {
            RectangleF rect = FieldRect(field);
            bool focused = field == focusField && !busy;
            int fill = theme.IsDark ? (focused ? 44 : 28) : (focused ? 210 : 150);
            using (GraphicsPath shape = RoundedRect(rect, S(8)))
            {
                using (var brush = new SolidBrush(Color.FromArgb(fill, 255, 255, 255)))
                {
                    g.FillPath(brush, shape);
                }
                if (focused)
                {
                    RectangleF ring = rect;
                    ring.Inflate(S(1), S(1));
                    using (GraphicsPath focus = RoundedRect(ring, S(9)))
                    using (var pen = new Pen(Color.FromArgb(200, theme.Accent), S(2)))
                    {
                        g.DrawPath(pen, focus);
                    }
                }
                else
                {
                    using (var pen = new Pen(theme.IsDark ? Color.FromArgb(36, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0), 1f))
                    {
                        g.DrawPath(pen, shape);
                    }
                }
            }

            string text = FieldText(field);
            RectangleF inner = FieldInner(field);
            float lineHeight = fieldFont.GetHeight(g);
            float y = rect.Y + (rect.Height - lineHeight) / 2;
            Region clip = g.Clip;
            g.SetClip(inner, CombineMode.Intersect);
            if (text.Length == 0)
            {
                if (!focused)
                {
                    using (var brush = new SolidBrush(theme.Secondary))
                    {
                        g.DrawString(placeholder, fieldFont, brush, inner.X, y, typographic);
                    }
                }
            }
            else
            {
                float scroll = focused ? FieldScroll(field) : 0;
                if (focused && selectAll)
                {
                    using (var brush = new SolidBrush(Color.FromArgb(90, theme.Accent)))
                    {
                        g.FillRectangle(brush, inner.X - scroll, y, TextWidth(text, fieldFont), lineHeight);
                    }
                }
                using (var brush = new SolidBrush(theme.Text))
                {
                    g.DrawString(text, fieldFont, brush, inner.X - scroll, y, typographic);
                }
            }
            if (focused && caretOn && !selectAll)
            {
                float x = inner.X - FieldScroll(field) + TextWidth(text.Substring(0, caret[field]), fieldFont);
                using (var pen = new Pen(theme.Text, Math.Max(1f, S(1))))
                {
                    g.DrawLine(pen, x, y + S(1), x, y + lineHeight - S(1));
                }
            }
            g.Clip = clip;
            clip.Dispose();
        }

        private void DrawIconCell(Graphics g, int index)
        {
            RectangleF cell = CellRect(0, index);
            string glyph = ProfileStore.Glyphs[index];
            bool chosen = draft.Glyph == glyph;
            bool hot = editorHover == HitIcon + index;
            if (chosen)
            {
                var preview = draft.Clone();
                preview.Glyph = glyph;
                DrawAvatar(g, cell, preview, cellGlyphFont, false);
            }
            else
            {
                using (var brush = new SolidBrush(theme.IsDark
                    ? Color.FromArgb(hot ? 40 : 20, 255, 255, 255)
                    : Color.FromArgb(hot ? 190 : 120, 255, 255, 255)))
                {
                    g.FillEllipse(brush, cell);
                }
                using (var brush = new SolidBrush(theme.Text))
                using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(glyph, cellGlyphFont, brush, cell, centred);
                }
            }
        }

        private void DrawColorCell(Graphics g, int index)
        {
            RectangleF cell = CellRect(1, index);
            Color from = ProfileStore.Gradients[index, 0], to = ProfileStore.Gradients[index, 1];
            bool chosen = draft.GradientFrom.ToArgb() == from.ToArgb() && draft.GradientTo.ToArgb() == to.ToArgb();
            bool hot = editorHover == HitColor + index;
            RectangleF dot = cell;
            dot.Inflate(-S(hot || chosen ? 4 : 5), -S(hot || chosen ? 4 : 5));
            using (var gradient = new LinearGradientBrush(dot, from, to, 45f))
            {
                g.FillEllipse(gradient, dot);
            }
            if (chosen)
            {
                RectangleF ring = cell;
                ring.Inflate(-S(1), -S(1));
                using (var pen = new Pen(theme.Text, S(2)))
                {
                    g.DrawEllipse(pen, ring);
                }
            }
        }

        // A segmented control, like the one in macOS: a glass bar with the
        // chosen segment raised.
        private void DrawBaseChoice(Graphics g)
        {
            var labels = new string[BaseOptionCount];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = i == 0 ? Lang.T("empty") : string.Format(Lang.T("like"), Profiles[i - 1].Name);
            }
            int hot = editorHover >= HitBase && editorHover < HitFound ? editorHover - HitBase : -1;
            DrawSegmented(g, BaseRect(), labels, baseChoice, hot);
        }

        private void DrawFoundChoice(Graphics g)
        {
            if (FoundCount == 0)
            {
                DrawText(g, Lang.T("noneFound"), labelFont, theme.Text, BaseRect(),
                    StringAlignment.Near, StringAlignment.Center);
                return;
            }
            var labels = new string[FoundCount];
            for (int i = 0; i < labels.Length; i++) labels[i] = Path.GetFileName(found[i]);
            int hot = editorHover >= HitFound ? editorHover - HitFound : -1;
            DrawSegmented(g, BaseRect(), labels, foundChoice, hot);
        }

        private void DrawSegmented(Graphics g, RectangleF bar, string[] labels, int chosenIndex, int hotIndex)
        {
            using (GraphicsPath shape = RoundedRect(bar, S(8)))
            using (var brush = new SolidBrush(theme.IsDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(100, 255, 255, 255)))
            {
                g.FillPath(brush, shape);
            }
            for (int i = 0; i < labels.Length; i++)
            {
                RectangleF segment = SegmentRect(bar, labels.Length, i);
                bool chosen = i == chosenIndex;
                bool hot = i == hotIndex;
                if (chosen || hot)
                {
                    RectangleF raised = segment;
                    raised.Inflate(-S(2), -S(2));
                    if (chosen)
                    {
                        DrawGlassCapsule(g, raised, S(6), true);
                    }
                    else
                    {
                        using (GraphicsPath shape = RoundedRect(raised, S(6)))
                        using (var brush = new SolidBrush(theme.CaptionHover))
                        {
                            g.FillPath(brush, shape);
                        }
                    }
                }
                RectangleF text = segment;
                text.Inflate(-S(6), 0);
                DrawText(g, labels[i], labelFont, chosen ? theme.Text : theme.Secondary, text,
                    StringAlignment.Center, StringAlignment.Center);
            }
        }

        private void DrawRemoveButton(Graphics g)
        {
            RectangleF rect = RemoveRect();
            bool hot = editorHover == HitRemove;
            if (removeArmed)
            {
                using (GraphicsPath shape = RoundedRect(rect, rect.Height / 2))
                using (var brush = new SolidBrush(Color.FromArgb(hot ? 255 : 230, Danger)))
                {
                    g.FillPath(brush, shape);
                }
                using (var white = new SolidBrush(Color.White))
                using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Lang.T("removeConfirm"), labelFont, white, rect, centred);
                }
            }
            else
            {
                DrawGlassCapsule(g, rect, rect.Height / 2, hot);
                using (var brush = new SolidBrush(Danger))
                using (var centred = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(Lang.T("remove"), labelFont, brush, rect, centred);
                }
            }
        }

        // ---------- Text helpers ----------

        // Text on clear glass gets a soft shadow (dark) or glow (light), so it
        // stays readable over whatever is behind the window.
        private void DrawCentered(Graphics g, string text, Font font, Color color,
            float left, float width, float top)
        {
            DrawText(g, text, font, color, new RectangleF(left, top, width, font.GetHeight(g) + 4),
                StringAlignment.Center, StringAlignment.Near);
        }

        private void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect,
            StringAlignment align, StringAlignment lineAlign)
        {
            using (var format = new StringFormat { Alignment = align, LineAlignment = lineAlign, Trimming = StringTrimming.EllipsisCharacter })
            {
                format.FormatFlags |= StringFormatFlags.NoWrap;
                if (glass && theme.TextShadow.A > 0)
                {
                    RectangleF below = rect;
                    below.Offset(0, S(1));
                    using (var shadow = new SolidBrush(theme.TextShadow))
                    {
                        g.DrawString(text, font, shadow, below, format);
                    }
                }
                using (var brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, rect, format);
                }
            }
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            radius = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
            float d = Math.Max(0.01f, radius * 2);
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static string FirstInstalled(params string[] names)
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (string name in names)
                {
                    foreach (FontFamily family in fonts.Families)
                    {
                        if (string.Equals(family.Name, name, StringComparison.OrdinalIgnoreCase)) return name;
                    }
                }
            }
            return names[names.Length - 1];
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animation.Dispose();
                caretTimer.Dispose();
                titleFont.Dispose();
                nameFont.Dispose();
                subtitleFont.Dispose();
                glyphFont.Dispose();
                captionIconFont.Dispose();
                labelFont.Dispose();
                fieldFont.Dispose();
                cellGlyphFont.Dispose();
                pencilFont.Dispose();
                measure.Dispose();
                measureBitmap.Dispose();
                typographic.Dispose();
                appIcon.Dispose();
                if (bigIcon != IntPtr.Zero) DestroyIcon(bigIcon);
                if (smallIcon != IntPtr.Zero) DestroyIcon(smallIcon);
            }
            base.Dispose(disposing);
        }
    }
}
