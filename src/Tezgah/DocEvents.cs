using System;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Tezgah
{
    /// <summary>
    /// Faz 0a: proves that application and document events fire inside SOLIDWORKS (incl. Ctrl+S hooks
    /// that the automatic part-code module will need later). For now every handler only logs and counts.
    /// </summary>
    internal sealed class DocEvents
    {
        private readonly AddIn _addIn;
        private readonly Dictionary<object, DocHook> _hooks = new Dictionary<object, DocHook>();

        public DocEvents(AddIn addIn) { _addIn = addIn; }

        public void Attach()
        {
            SldWorks app = _addIn.App;
            app.ActiveModelDocChangeNotify += OnActiveDocChange;
            app.DocumentLoadNotify2 += OnDocLoad;
            app.FileOpenPostNotify += OnFileOpenPost;

            var doc = (ModelDoc2)app.GetFirstDocument();
            while (doc != null)
            {
                Hook(doc);
                doc = (ModelDoc2)doc.GetNext();
            }
            Log.Info($"Olaylar baglandi, acik belge: {_hooks.Count}");
        }

        public void Detach()
        {
            SldWorks app = _addIn.App;
            if (app != null)
            {
                app.ActiveModelDocChangeNotify -= OnActiveDocChange;
                app.DocumentLoadNotify2 -= OnDocLoad;
                app.FileOpenPostNotify -= OnFileOpenPost;
            }
            foreach (DocHook h in new List<DocHook>(_hooks.Values)) h.Detach();
            _hooks.Clear();
        }

        private int OnActiveDocChange()
        {
            Safe("ActiveModelDocChangeNotify", () => { if (_addIn.App.ActiveDoc is ModelDoc2 d) Hook(d); });
            return 0;
        }

        private int OnDocLoad(string docTitle, string docPath)
        {
            Safe("DocumentLoadNotify2", () =>
            {
                // Also fires for invisible documents opened by macros/API.
                if (_addIn.App.GetOpenDocumentByName(string.IsNullOrEmpty(docPath) ? docTitle : docPath) is ModelDoc2 d) Hook(d);
            });
            return 0;
        }

        private int OnFileOpenPost(string fileName)
        {
            Safe("FileOpenPostNotify", () => Log.Info("Acildi: " + fileName));
            return 0;
        }

        private void Hook(ModelDoc2 doc)
        {
            if (doc == null || _hooks.ContainsKey(doc)) return;
            var h = new DocHook(this, doc);
            _hooks[doc] = h;
            h.Attach();
        }

        internal void Unhook(DocHook h)
        {
            _hooks.Remove(h.Doc);
        }

        internal void Safe(string evt, Action a)
        {
            _addIn.Count(evt);
            try { a(); }
            catch (Exception ex) { Log.Error("Olay hatasi " + evt, ex); }
        }

        /// <summary>Per-document sinks. Return 0 = let SOLIDWORKS continue (never cancel in Faz 0a).</summary>
        internal sealed class DocHook
        {
            private readonly DocEvents _owner;
            public readonly ModelDoc2 Doc;
            private readonly int _type;

            public DocHook(DocEvents owner, ModelDoc2 doc)
            {
                _owner = owner;
                Doc = doc;
                _type = doc.GetType();
            }

            private string Name => SafeTitle(Doc);

            public void Attach()
            {
                switch (_type)
                {
                    case (int)swDocumentTypes_e.swDocPART:
                        var p = (PartDoc)Doc;
                        p.FileSaveNotify += OnSave;
                        p.FileSaveAsNotify2 += OnSaveAs;
                        p.FileSavePostNotify += OnSavePost;
                        p.DestroyNotify2 += OnDestroy;
                        break;
                    case (int)swDocumentTypes_e.swDocASSEMBLY:
                        var a = (AssemblyDoc)Doc;
                        a.FileSaveNotify += OnSave;
                        a.FileSaveAsNotify2 += OnSaveAs;
                        a.FileSavePostNotify += OnSavePost;
                        a.DestroyNotify2 += OnDestroy;
                        break;
                    case (int)swDocumentTypes_e.swDocDRAWING:
                        var d = (DrawingDoc)Doc;
                        d.FileSaveNotify += OnSave;
                        d.FileSaveAsNotify2 += OnSaveAs;
                        d.FileSavePostNotify += OnSavePost;
                        d.DestroyNotify2 += OnDestroy;
                        break;
                }
                Log.Info($"Belge olaylari baglandi: {Name} (tip {_type})");
            }

            public void Detach()
            {
                try
                {
                    switch (_type)
                    {
                        case (int)swDocumentTypes_e.swDocPART:
                            var p = (PartDoc)Doc;
                            p.FileSaveNotify -= OnSave;
                            p.FileSaveAsNotify2 -= OnSaveAs;
                            p.FileSavePostNotify -= OnSavePost;
                            p.DestroyNotify2 -= OnDestroy;
                            break;
                        case (int)swDocumentTypes_e.swDocASSEMBLY:
                            var a = (AssemblyDoc)Doc;
                            a.FileSaveNotify -= OnSave;
                            a.FileSaveAsNotify2 -= OnSaveAs;
                            a.FileSavePostNotify -= OnSavePost;
                            a.DestroyNotify2 -= OnDestroy;
                            break;
                        case (int)swDocumentTypes_e.swDocDRAWING:
                            var d = (DrawingDoc)Doc;
                            d.FileSaveNotify -= OnSave;
                            d.FileSaveAsNotify2 -= OnSaveAs;
                            d.FileSavePostNotify -= OnSavePost;
                            d.DestroyNotify2 -= OnDestroy;
                            break;
                    }
                }
                catch (Exception ex) { Log.Error("Olay ayirma hatasi", ex); }
                _owner.Unhook(this);
            }

            private int OnSave(string fileName)
            {
                _owner.Safe("FileSaveNotify", () => Log.Info("Kaydet (Ctrl+S): " + fileName));
                return 0;
            }

            private int OnSaveAs(string fileName)
            {
                _owner.Safe("FileSaveAsNotify2", () => Log.Info("Farkli kaydet: " + Name + " -> " + fileName));
                return 0;
            }

            private int OnSavePost(int saveType, string fileName)
            {
                _owner.Safe("FileSavePostNotify", () => Log.Info($"Kaydedildi ({saveType}): {fileName}"));
                return 0;
            }

            private int OnDestroy(int destroyType)
            {
                _owner.Safe("DestroyNotify2", () =>
                {
                    Log.Info($"Kapandi ({destroyType}): {Name}");
                    if (destroyType == (int)swDestroyNotifyType_e.swDestroyNotifyDestroy) Detach();
                });
                return 0;
            }
        }

        internal static string SafeTitle(ModelDoc2 d)
        {
            try { return d.GetTitle(); } catch { return "?"; }
        }
    }
}
