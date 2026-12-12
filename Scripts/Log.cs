using System.Collections.Generic;
using UnityEngine;

namespace CommanderImmersion
{
    public static class Log
    {
        private static readonly HashSet<string> Seen = new HashSet<string>();

        public static void Info(string message) => Debug.Log("[CMDIMM] " + message);

        /// <summary>Chaque avertissement une seule fois : une erreur par image noierait le journal du joueur.</summary>
        public static void Warn(string message)
        {
            if (Seen.Count < 200 && Seen.Add(message)) Debug.LogWarning("[CMDIMM] " + message);
        }
    }
}
