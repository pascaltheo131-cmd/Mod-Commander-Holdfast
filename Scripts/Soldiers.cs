using System.Collections.Generic;
using UnityEngine;

namespace CommanderImmersion
{
    public class Soldier
    {
        public int Id;
        public string Name = "";
        public bool IsBot;
        public int Faction;
        public int PlayerClass;
        /// <summary>Objet du personnage ; détruit par le jeu à tout moment, toujours tester null.</summary>
        public GameObject Body;
        public bool Alive;
    }

    /// <summary>Joueurs et bots connus du client, tenus à jour par ImmersionMod avant l'appel des chantiers.</summary>
    public static class Soldiers
    {
        public static readonly Dictionary<int, Soldier> All = new Dictionary<int, Soldier>();

        public static Soldier Get(int id) => All.TryGetValue(id, out var s) ? s : null;

        internal static Soldier Ensure(int id)
        {
            if (!All.TryGetValue(id, out var s)) All[id] = s = new Soldier { Id = id };
            return s;
        }
    }
}
