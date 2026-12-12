using HoldfastSharedMethods;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>
    /// Un chantier du mod. Chaque appel est protégé par ImmersionMod : une exception ne touche ni le jeu ni les autres chantiers.
    /// Les enums du jeu sont en retard côté mod : comparer des entiers (voir Mod-Commander-Holdfast/docs/API.md §2).
    /// </summary>
    public abstract class Feature
    {
        public abstract string Name { get; }

        /// <summary>Réglage du serveur « mod_variable CMDIMM:clé:valeur », déjà découpé.</summary>
        public virtual void OnConfig(string key, string value) { }
        public virtual void OnRound(string mapName, int attacker, int defender, int gameplayMode) { }
        public virtual void OnJoined(int playerId, string name, bool isBot) { }
        public virtual void OnLeft(int playerId) { }
        public virtual void OnSpawned(int playerId, int faction, int playerClass, GameObject body) { }
        public virtual void OnHurt(int playerId, int oldHp, int newHp, int reason) { }
        public virtual void OnKilled(int killerId, int victimId, int reason) { }
        public virtual void OnShoot(int playerId, bool dryShot) { }
        public virtual void OnObjectDamaged(GameObject target, int oldHp, int newHp) { }
        /// <summary>Données muettes de Commander (quiet*), texte qui suit « CMDIMM| ».</summary>
        public virtual void OnServerData(string data) { }

        public virtual void Tick() { }
        public virtual void Gui() { }
        /// <summary>Retire tout ce que le chantier a créé ou modifié : mod coupé par le joueur, ou déchargé au changement de carte.</summary>
        public virtual void Clear() { }
    }
}
