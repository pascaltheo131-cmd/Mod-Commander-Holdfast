using System;
using HoldfastSharedMethods;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>
    /// Partie « immersion » de Commander, chez le joueur PC (load_mod_client_only) : visuel seulement, aucune action sur le jeu, aucun
    /// envoi réseau. Le jeu crée aussi cette classe sur le serveur, où elle ne fait rien (_isClient reste faux ; CommanderMod : l'inverse).
    /// Le mod est rechargé à chaque carte : l'état est statique et ImmersionLoop nettoie l'ancien chargement.
    /// </summary>
    public class ImmersionMod : IHoldfastSharedMethods
    {
        private const string DataPrefix = "CMDIMM|";
        private const string ConfigPrefix = "CMDIMM:";
        private const string EnabledKey = "CommanderImmersion.Enabled";

        // Aucun champ statique initialisé ici (ni dans CommanderMod) : il crée un constructeur statique, et uMod, qui les cherche
        // aussi, ne sait plus lequel appeler (AmbiguousMatchException) : le serveur reste bloqué au chargement. Voir tests/chargement.
        private static Feature[] _features;
        private static bool _isClient;
        private static bool _enabled;
        public static bool Active => _isClient && _enabled;

        public static void Each(string what, Action<Feature> call)
        {
            _features ??= new Feature[] { new CarnetFeature(), new TerrainFeature(), new UniformsFeature() };
            foreach (var f in _features)
            {
                try { call(f); }
                // e.Message seulement : e.GetType passe par System.Reflection, refusé par uMod.
                catch (Exception e) { Log.Warn(f.Name + " / " + what + " : " + e.Message); }
            }
        }

        public static void Toggle()
        {
            _enabled = !_enabled;
            PlayerPrefs.SetInt(EnabledKey, _enabled ? 1 : 0);
            if (!_enabled) Each("Clear", f => f.Clear());
            Log.Info(_enabled ? "activé" : "coupé");
        }

        public void PassConfigVariables(string[] value)
        {
            if (value == null) return;
            foreach (var raw in value)
            {
                if (raw == null || !raw.StartsWith(ConfigPrefix, StringComparison.Ordinal)) continue;
                var parts = raw.Substring(ConfigPrefix.Length).Split(new[] { ':' }, 2);
                if (parts.Length == 2) Each("OnConfig", f => f.OnConfig(parts[0].Trim(), parts[1].Trim()));
            }
        }

        public void OnIsClient(bool client, ulong steamId)
        {
            if (!client) return;
            _isClient = true;
            _enabled = PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            ImmersionLoop.Ensure();
            Log.Info("Commander immersion (" + HoldfastCommander.CommanderMod.BuildDate + ") chargé.");
        }

        public void OnRoundDetails(int roundId, string serverName, string mapName, FactionCountry attackingFaction,
            FactionCountry defendingFaction, GameplayMode gameplayMode, GameType gameType)
        {
            if (!_isClient) return;
            Each("Clear", f => f.Clear());
            Each("OnRound", f => f.OnRound(mapName, (int)attackingFaction, (int)defendingFaction, (int)gameplayMode));
        }

        public void OnPlayerJoined(int playerId, ulong steamId, string name, string regimentTag, bool isBot)
        {
            if (!_isClient) return;
            var s = Soldiers.Ensure(playerId);
            s.Name = name ?? "";
            s.IsBot = isBot;
            if (Active) Each("OnJoined", f => f.OnJoined(playerId, s.Name, isBot));
        }

        public void OnPlayerLeft(int playerId)
        {
            if (Active) Each("OnLeft", f => f.OnLeft(playerId));
            Soldiers.All.Remove(playerId);
        }

        public void OnPlayerSpawned(int playerId, int spawnSectionId, FactionCountry playerFaction, PlayerClass playerClass,
            int uniformId, GameObject playerObject)
        {
            if (!_isClient) return;
            var s = Soldiers.Ensure(playerId);
            s.Faction = (int)playerFaction;
            s.PlayerClass = (int)playerClass;
            s.Body = playerObject;
            s.Alive = true;
            if (Active) Each("OnSpawned", f => f.OnSpawned(playerId, s.Faction, s.PlayerClass, playerObject));
        }

        public void OnPlayerHurt(int playerId, byte oldHp, byte newHp, EntityHealthChangedReason reason)
        {
            var s = Soldiers.Get(playerId);
            if (s != null && newHp == 0) s.Alive = false;
            if (Active) Each("OnHurt", f => f.OnHurt(playerId, oldHp, newHp, (int)reason));
        }

        public void OnPlayerKilledPlayer(int killerPlayerId, int victimPlayerId, EntityHealthChangedReason reason, string details)
        {
            var s = Soldiers.Get(victimPlayerId);
            if (s != null) s.Alive = false;
            if (Active) Each("OnKilled", f => f.OnKilled(killerPlayerId, victimPlayerId, (int)reason));
        }

        public void OnPlayerShoot(int playerId, bool dryShot)
        {
            if (Active) Each("OnShoot", f => f.OnShoot(playerId, dryShot));
        }

        public void OnDamageableObjectDamaged(GameObject damageableObject, int damageableObjectId, int shipId, int oldHp, int newHp)
        {
            if (Active) Each("OnObjectDamaged", f => f.OnObjectDamaged(damageableObject, oldHp, newHp));
        }

        public void OnInteractableObjectInteraction(int playerId, int interactableObjectId, GameObject interactableObject,
            InteractionActivationType interactionActivationType, int nextActivationStateTransitionIndex) { }

        public void OnTextMessage(int playerId, TextChatChannel channel, string text)
        {
            if (!Active || playerId != -1 || text == null || !text.StartsWith(DataPrefix, StringComparison.Ordinal)) return;
            var data = text.Substring(DataPrefix.Length);
            Each("OnServerData", f => f.OnServerData(data));
        }

        public void OnSyncValueState(int value) { }
        public void OnUpdateSyncedTime(double time) { }
        public void OnUpdateElapsedTime(float time) { }
        public void OnUpdateTimeRemaining(float time) { }
        public void OnIsServer(bool server) { }
        public void OnScorableAction(int playerId, int score, ScorableActionType reason) { }
        public void OnShotInfo(int playerId, int shotCount, Vector3[][] shotsPointsPositions, float[] trajectileDistances,
            float[] distanceFromFiringPositions, float[] horizontalDeviationAngles, float[] maxHorizontalDeviationAngles,
            float[] muzzleVelocities, float[] gravities, float[] damageHitBaseDamages, float[] damageRangeUnitValues,
            float[] damagePostTraitAndBuffValues, float[] totalDamages, Vector3[] hitPositions, Vector3[] hitDirections,
            int[] hitPlayerIds, int[] hitDamageableObjectIds, int[] hitShipIds, int[] hitVehicleIds) { }
        public void OnPlayerBlock(int attackingPlayerId, int defendingPlayerId) { }
        public void OnPlayerMeleeStartSecondaryAttack(int playerId) { }
        public void OnPlayerWeaponSwitch(int playerId, string weapon) { }
        public void OnPlayerStartCarry(int playerId, CarryableObjectType carryableObject) { }
        public void OnPlayerEndCarry(int playerId) { }
        public void OnPlayerShout(int playerId, CharacterVoicePhrase voicePhrase) { }
        public void OnConsoleCommand(string input, string output, bool success) { }
        public void OnRCLogin(int playerId, string inputPassword, bool isLoggedIn) { }
        public void OnRCCommand(int playerId, string input, string output, bool success) { }
        public void OnAdminPlayerAction(int playerId, int adminId, ServerAdminAction action, string reason) { }
        public void OnEmplacementPlaced(int itemId, GameObject objectBuilt, EmplacementType emplacementType) { }
        public void OnEmplacementConstructed(int itemId) { }
        public void OnCapturePointCaptured(int capturePoint) { }
        public void OnCapturePointOwnerChanged(int capturePoint, FactionCountry factionCountry) { }
        public void OnCapturePointDataUpdated(int capturePoint, int defendingPlayerCount, int attackingPlayerCount) { }
        public void OnBuffStart(int playerId, BuffType buff) { }
        public void OnBuffStop(int playerId, BuffType buff) { }
        public void OnRoundEndFactionWinner(FactionCountry factionCountry, FactionRoundWinnerReason reason) { }
        public void OnRoundEndPlayerWinner(int playerId) { }
        public void OnVehicleSpawned(int vehicleId, FactionCountry vehicleFaction, PlayerClass vehicleClass, GameObject vehicleObject, int ownerPlayerId) { }
        public void OnVehicleHurt(int vehicleId, byte oldHp, byte newHp, EntityHealthChangedReason reason) { }
        public void OnPlayerKilledVehicle(int killerPlayerId, int victimVehicleId, EntityHealthChangedReason reason, string details) { }
        public void OnShipSpawned(int shipId, GameObject shipObject, FactionCountry shipfaction, ShipType shipType, int shipName) { }
        public void OnShipDamaged(int shipId, int oldHp, int newHp) { }
    }
}
