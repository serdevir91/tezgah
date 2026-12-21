using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>Builds the command group, the menu/toolbar and one TEZGAH ribbon tab per document type.</summary>
    internal static class Ribbon
    {
        private static readonly swDocumentTypes_e[] DocTypes =
            { swDocumentTypes_e.swDocPART, swDocumentTypes_e.swDocASSEMBLY, swDocumentTypes_e.swDocDRAWING };

        public static void Create(ICommandManager cmdMgr, int groupId, List<int> tabDocTypes)
        {
            Commands.Rebuild();
            List<CmdDef> cmds = Commands.All;
            string[] cmdIcons = null, mainIcons = null;
            try { (cmdIcons, mainIcons) = Icons.Build(cmds, Commands.Groups); }
            catch (Exception ex) { Log.Error("Could not draw icons, continuing without icons", ex); }

            int err = 0;
            // ignorePreviousVersion = true: the command list can change at runtime (user macros), never reuse a cached layout.
            CommandGroup g = cmdMgr.CreateCommandGroup2(groupId, AddIn.Title, AddIn.Description, AddIn.Description, -1, true, ref err);
            if (cmdIcons != null) g.IconList = cmdIcons;
            if (mainIcons != null) g.MainIconList = mainIcons;

            int opt = (int)(swCommandItemType_e.swMenuItem | swCommandItemType_e.swToolbarItem);
            var itemIndex = new int[cmds.Count];
            foreach (CmdDef c in cmds)
                itemIndex[c.Index] = g.AddCommandItem2(c.Title, -1, c.Hint, c.Title, c.Index, $"Cmd({c.Index})", $"CmdEnable({c.Index})", c.Index, opt);

            g.HasToolbar = true;
            g.HasMenu = true;
            g.Activate();
            Log.Info($"CommandGroup ready: {cmds.Count} commands, err={err}");

            foreach (swDocumentTypes_e dt in DocTypes)
            {
                int type = (int)dt;
                CommandTab old = cmdMgr.GetCommandTab(type, AddIn.Title);
                if (old != null) cmdMgr.RemoveCommandTab(old);
                CommandTab tab = cmdMgr.AddCommandTab(type, AddIn.Title);
                foreach (string grp in Commands.Groups)
                {
                    var inGroup = cmds.Where(c => c.Group == grp).ToList();
                    if (inGroup.Count == 0) continue;
                    CommandTabBox box = tab.AddCommandTabBox();
                    int[] ids = inGroup.Select(c => g.CommandID[itemIndex[c.Index]]).ToArray();
                    int[] text = inGroup.Select(c => (int)swCommandTabButtonTextDisplay_e.swCommandTabButton_TextBelow).ToArray();
                    box.AddCommands(ids, text);
                }
                tabDocTypes.Add(type);
            }
            Log.Info("Ribbon tabs ready: " + string.Join(", ", Commands.Groups));
        }

        public static void Remove(ICommandManager cmdMgr, int groupId, List<int> tabDocTypes)
        {
            if (cmdMgr == null) return;
            foreach (int type in tabDocTypes)
            {
                CommandTab tab = cmdMgr.GetCommandTab(type, AddIn.Title);
                if (tab != null) cmdMgr.RemoveCommandTab(tab);
            }
            tabDocTypes.Clear();
            cmdMgr.RemoveCommandGroup2(groupId, true);
        }
    }
}
