using System.Collections.Generic;
using System.Linq;

namespace Tezgah
{
    internal enum CmdKind { Macro, Settings, Ai, SelfTest, OpenLog, About }

    /// <summary>One ribbon button. Index = position in the icon strip, the callback argument and the user id.</summary>
    internal sealed class CmdDef
    {
        public int Index;
        public string Title;
        public string Hint;
        public string Group;
        public CmdKind Kind;
        public MacroDef Macro;
        public string IconText;
    }

    internal static class Commands
    {
        public const string ToolGroup = "Tezgah";

        public static List<CmdDef> All { get; private set; } = new List<CmdDef>();

        /// <summary>Ribbon groups in display order: built-in macro groups, user groups, then the Tezgah tools.</summary>
        public static List<string> Groups { get; private set; } = new List<string>();

        public static void Rebuild()
        {
            List<MacroDef> macros = Catalog.Load();
            var l = new List<CmdDef>();
            foreach (MacroDef m in macros)
                l.Add(new CmdDef { Title = m.Title, Hint = m.Description, Group = m.Group, Kind = CmdKind.Macro, Macro = m, IconText = Initials(m.Title) });

            void T(string title, CmdKind kind, string hint, string icon) =>
                l.Add(new CmdDef { Title = title, Hint = hint, Group = ToolGroup, Kind = kind, IconText = icon });
            T("Ayarlar", CmdKind.Settings, "Tüm makro ayarları, makro ekleme ve yapay zeka bağlantısı tek pencerede", "⚙");
            T("AI bağlantısı", CmdKind.Ai, "Claude, Codex ve diğer yapay zekaları SOLIDWORKS'e bağlar", "AI");
            T("Öz-test", CmdKind.SelfTest, "Eklentinin durumunu denetler ve rapor yazar", "?");
            T("Kayıt dosyası", CmdKind.OpenLog, "Eklenti kayıt dosyasını açar", "LOG");
            T("Hakkında", CmdKind.About, "Sürüm bilgisi", "i");

            var groups = new List<string>();
            foreach (string g in Catalog.BuiltInGroupOrder) if (l.Any(c => c.Group == g)) groups.Add(g);
            foreach (CmdDef c in l) if (!groups.Contains(c.Group) && c.Group != ToolGroup) groups.Add(c.Group);
            groups.Add(ToolGroup);

            // Order the list by group so icon strip index = ribbon order
            l = groups.SelectMany(g => l.Where(c => c.Group == g)).ToList();
            for (int i = 0; i < l.Count; i++) l[i].Index = i;
            All = l;
            Groups = groups;
        }

        private static string Initials(string title)
        {
            var words = title.Split(new[] { ' ', '-', '_', '/', '(' }, System.StringSplitOptions.RemoveEmptyEntries)
                             .Where(w => char.IsLetterOrDigit(w[0])).ToList();
            if (words.Count == 0) return "M";
            string s = words.Count == 1 ? words[0].Substring(0, System.Math.Min(2, words[0].Length)) : "" + words[0][0] + words[1][0];
            return s.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
        }
    }
}
