using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Carnet de l'officier (CMD:carnet) : état de sa ligne envoyé à chaque officier humain, affiché chez lui par CarnetFeature.
    /// Message muet du jeu : rien à l'écran ni au chat, rien dans logs_adminactions ni au webhook Discord.
    /// </summary>
    public static class Carnet
    {
        private const float CheckInterval = 0.25f;
        private const float MinInterval = 1f;
        /// <summary>Rappel sans changement : le client masque le carnet quand il ne reçoit plus rien.</summary>
        private const float Reminder = 5f;

        private class Sent
        {
            public string Text;
            public float At;
        }

        private static readonly Dictionary<int, Sent> Last = new Dictionary<int, Sent>();
        private static readonly HashSet<int> WithLine = new HashSet<int>();
        private static readonly List<int> Gone = new List<int>();
        private static float _next;

        /// <summary>Nouvelle manche : l'horloge repart de zéro et le mod est rechargé chez les joueurs.</summary>
        public static void Reset()
        {
            Last.Clear();
            _next = 0f;
        }

        public static void Tick(float now)
        {
            if (!CommanderConfig.CarnetEnabled || now < _next) return;
            _next = now + CheckInterval;
            WithLine.Clear();
            foreach (var line in LineManager.ActiveLines())
            {
                if (line.Owner.IsAi || line.Orphaned || line.IsNaval || line.IsCrew) continue;
                var id = line.Owner.PlayerId;
                var officer = Players.Get(id);
                if (officer == null || officer.IsBot) continue;
                WithLine.Add(id);
                var text = Describe(line);
                if (Last.TryGetValue(id, out var sent) && now - sent.At < (sent.Text == text ? Reminder : MinInterval)) continue;
                if (FrameStats.CommandsThisFrame >= FrameStats.CommandBudget) continue;
                if (sent == null) Last[id] = sent = new Sent();
                sent.Text = text;
                sent.At = now;
                ServerConsole.Quiet(id, text);
            }

            Gone.Clear();
            foreach (var pair in Last)
                if (!WithLine.Contains(pair.Key) && now - pair.Value.At >= MinInterval) Gone.Add(pair.Key);
            foreach (var id in Gone)
            {
                if (FrameStats.CommandsThisFrame >= FrameStats.CommandBudget) return;
                Last.Remove(id);
                if (Players.Get(id) != null) ServerConsole.Quiet(id, CarnetFormat.End);
            }
        }

        private static string Describe(Line line)
        {
            int alive = 0, loaded = 0, reloading = 0;
            foreach (var b in line.Bots)
            {
                if (!b.Alive) continue;
                alive++;
                if (!b.IsLineSoldier) continue;
                if (b.Reloading) reloading++;
                else if (b.Loaded) loaded++;
            }
            if (line.IsCavalry) loaded = reloading = -1;
            // Moral par pas de 5 : il remonte en continu, chaque point ferait un message.
            var morale = Morale.Enabled ? Mathf.RoundToInt(line.Morale / 5f) * 5 : -1;
            return CarnetFormat.Line(alive, line.Losses, loaded, reloading, (int)line.Mode, line.FireAtWill, morale);
        }
    }
}
