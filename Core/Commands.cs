using System;
using System.Windows.Forms;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Windows;

[assembly: CommandClass(typeof(CadSectionTool.Core.Commands))]

namespace CadSectionTool.Core
{
    public class Commands : IExtensionApplication
    {
        private static PaletteSet _palette;
        private const string PaletteTitle = "剖面工具 (QP)";

        public void Initialize()
        {
            CreatePalette();
        }

        public void Terminate()
        {
            try
            {
                if (_palette != null && !_palette.IsDisposed)
                {
                    _palette.Visible = false;
                    _palette.Dispose();
                    _palette = null;
                }
            }
            catch { }
        }

        private void CreatePalette()
        {
            if (_palette != null) return;

            _palette = new PaletteSet(PaletteTitle)
            {
                DockEnabled = (DockSides)((int)DockSides.Left + (int)DockSides.Right),
                Style = PaletteSetStyles.NameEditable | PaletteSetStyles.ShowPropertiesMenu
            };

            var ctl = new ProfileToolControl();
            _palette.Add("主控", ctl);
            _palette.Visible = false;
        }

        [CommandMethod("QPTOOL", CommandFlags.Modal)]
        public void ShowProfileTool()
        {
            if (_palette == null) CreatePalette();
            if (_palette != null)
            {
                _palette.Visible = true;
                try { _palette.Activate(0); } catch { }
            }
        }
    }
}
