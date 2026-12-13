using System;
using System.Collections.Generic;
using System.IO;

namespace CadreCapture
{
    /// <summary>Réglages gardés dans CadreCapture.ini, à côté du programme.</summary>
    public class Settings
    {
        readonly string path;
        readonly Dictionary<string, string> v = new Dictionary<string, string>();

        public Settings(string path)
        {
            this.path = path;
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) v[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public string Get(string key, string def) { string s; return v.TryGetValue(key, out s) && s != "" ? s : def; }
        public bool On(string key, bool def) { return Get(key, def ? "1" : "0") == "1"; }

        /// <summary>Change la valeur sans écrire le fichier (pendant un geste).</summary>
        public void SetQuiet(string key, string value) { v[key] = value; }

        public void Set(string key, string value)
        {
            v[key] = value;
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> p in v) lines.Add(p.Key + "=" + p.Value);
            try { File.WriteAllLines(path, lines.ToArray()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Dossier par défaut, à la racine du profil. Pas dans Vidéos ni Images : la protection contre les
        /// rançongiciels de Windows (accès contrôlé aux dossiers) y bloque les programmes qu'elle ne connaît pas.
        /// </summary>
        public static readonly string DefaultFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "CadreCapture");

        public string Folder { get { return Get("dossier", DefaultFolder); } }

        /// <summary>Dossier refusé lors du dernier appel à Ready, sinon null.</summary>
        public string Refused;

        /// <summary>Vérifie qu'on peut vraiment écrire dans le dossier ; sinon revient au dossier par défaut.</summary>
        public string Ready()
        {
            Refused = null;
            if (!CanWrite(Folder) && Folder != DefaultFolder)
            {
                Refused = Folder;
                Set("dossier", "");
            }
            Directory.CreateDirectory(Folder);
            return Folder;
        }

        static bool CanWrite(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string probe = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>Nom de fichier daté, jamais déjà pris.</summary>
        public string NewFile(string kind, string ext)
        {
            string stem = Path.Combine(Ready(), kind + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
            string f = stem + ext;
            for (int i = 2; File.Exists(f); i++) f = stem + " (" + i + ")" + ext;
            return f;
        }
    }
}
