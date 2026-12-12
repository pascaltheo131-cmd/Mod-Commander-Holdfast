using System;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>Gestes de la fête de victoire : les émotes du jeu, que tous les joueurs voient, sans mod client.</summary>
    public static class Gestures
    {
        private static Type _actionType;
        private static bool _unavailable;

        /// <summary>
        /// Commence un geste. La commande « playerAction » ne convient pas [CODE, uLinkStrictPlatformerCreator.HandleOwnerPacketActions] :
        /// sans StartGestureAnimation le geste n'atteint pas l'état diffusé aux clients, et avec, le paquet suivant du bot l'arrête.
        /// On appelle donc PlayerBase.ExecutePlayerAction par SendMessage, qui exige le vrai type de l'enum (un entier est refusé).
        /// </summary>
        public static void Play(Bot bot, int action)
        {
            Stop(bot);
            if (bot.Alive && Send(bot, action)) bot.Gesture = action;
        }

        public static void Stop(Bot bot)
        {
            if (bot.Gesture == 0) return;
            bot.Gesture = 0;
            if (bot.Alive) Send(bot, GameIds.PlayerActions.StopGestureAnimation); // la mort efface déjà l'état
        }

        private static bool Send(Bot bot, int action)
        {
            if (_unavailable) return false;
            var body = bot.Info?.Body;
            if (body == null) return false;
            if (_actionType == null) _actionType = Type.GetType("HoldfastGame.PlayerActions, HoldfastEnums.Runtime");
            var player = body.GetComponent("ServerPlayerBase");
            if (_actionType == null || player == null)
            {
                _unavailable = true;
                CmdLog.Warn("Gestes des bots indisponibles : le jeu a changé (PlayerActions ou ServerPlayerBase introuvable).");
                return false;
            }
            player.SendMessage("ExecutePlayerAction", Enum.ToObject(_actionType, action), SendMessageOptions.RequireReceiver);
            return true;
        }
    }
}
