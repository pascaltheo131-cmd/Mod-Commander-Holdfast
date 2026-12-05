using System.Collections.Generic;
using UnityEngine;

namespace HoldfastCommander
{
    /// <summary>
    /// Ordres de l'officier à sa ligne, selon la répartition retenue (docs/PLAN.md, 31/10/2026) :
    /// - menu d'ordres officier (OnOfficerOrderStart) pour les ordres principaux ;
    /// - phrases vocales (OnPlayerShout) pour le reste, et aussi pour les ordres principaux criés sans le menu.
    /// Un ordre du menu ne déclenche pas OnPlayerShout pour l'officier (chaque client joue la phrase lui-même) ; les bots, eux,
    /// crient des acclamations : leurs phrases sont filtrées dans CommanderMod (docs/CARBONPLAYERS.md §5.1).
    /// Anti-doublon gardé pour les phrases criées à la main : une phrase équivalente à l'ordre du menu donné juste avant
    /// (dans CMD:dedupwindow) est ignorée, pour ne pas exécuter deux fois le même ordre.
    /// Limite du jeu : 5 phrases par 30 s par joueur, les ordres par phrases ne peuvent pas s'enchaîner vite.
    /// </summary>
    public static class Orders
    {
        // Phrases équivalentes à chaque ordre du menu : celles de notre table, plus celle que le jeu associe à l'ordre
        // (FormLine → StandGround, Reinforce → Help, BreakRankAndFollow → Compliment), au cas où elle arriverait quand même [TEST].
        private static readonly Dictionary<int, int[]> PhrasesOfOrder = new Dictionary<int, int[]>
        {
            { GameIds.HighCommandOrderType.OfficerFormLine, new[] { GameIds.CharacterVoicePhrase.StandGround } },
            { GameIds.HighCommandOrderType.OfficerCharge, new[] { GameIds.CharacterVoicePhrase.Charge } },
            { GameIds.HighCommandOrderType.OfficerFire, new[] { GameIds.CharacterVoicePhrase.Fire } },
            { GameIds.HighCommandOrderType.OfficerFireAtWill, new[] { GameIds.CharacterVoicePhrase.FireAtWill } },
            { GameIds.HighCommandOrderType.OfficerCeaseFire, new[] { GameIds.CharacterVoicePhrase.CeaseFire } },
            { GameIds.HighCommandOrderType.OfficerMakeReady, new[] { GameIds.CharacterVoicePhrase.MakeReady, GameIds.CharacterVoicePhrase.TakeAim } },
            { GameIds.HighCommandOrderType.OfficerBreakRankAndFollow, new[] { GameIds.CharacterVoicePhrase.Follow, GameIds.CharacterVoicePhrase.Compliment } },
            { GameIds.HighCommandOrderType.OfficerReinforce, new[] { GameIds.CharacterVoicePhrase.Reinforce, GameIds.CharacterVoicePhrase.Help } },
        };

        // Au-delà de cette distance de l'officier, la position d'un ordre de charge est prise comme cible.
        private const float PointedTargetDistance = 5f;

        /// <summary>Ordre du menu officier, accepté par le jeu (OnOfficerOrderStart).</summary>
        public static void OnOfficerOrder(int officerId, int order, Vector3 position, float yaw, float now)
        {
            // Ordres du capitaine de navire : jamais traités comme des ordres de ligne terrestre.
            if (CommanderConfig.Naval && NavalRules.IsCaptainOrder(order))
            {
                NavalCrew.OnCaptainOrder(officerId, order, now);
                return;
            }
            // Ralliement d'un sergent joueur : remonte le moral des lignes de son camp autour de lui (lot A, n° 4).
            if (order == GameIds.HighCommandOrderType.SergeantRally)
            {
                LineManager.OnSergeantRally(officerId, position, now);
                return;
            }
            // Les sergents repris disposent de leur propre roue : mêmes actions sur leur ligne.
            switch (order)
            {
                case 9: order = GameIds.HighCommandOrderType.OfficerFormLine; break;
                case 10: order = GameIds.HighCommandOrderType.OfficerFire; break;
                case 11: order = GameIds.HighCommandOrderType.OfficerFireAtWill; break;
                case 13: order = GameIds.HighCommandOrderType.OfficerBreakRankAndFollow; break;
                case 14: order = GameIds.HighCommandOrderType.OfficerMakeReady; break;
                case 15: order = GameIds.HighCommandOrderType.OfficerCeaseFire; break;
            }
            var c = LineManager.GetCommander(officerId);
            if (c == null || !c.HasLine)
            {
                // Déclencheur sans chat (joueurs console) : l'ordre Renfort d'un officier sans ligne lève une ligne par défaut.
                if (order == GameIds.HighCommandOrderType.OfficerReinforce) RaiseDefault(officerId);
                return;
            }
            if (c.Line.IsCrew || c.Line.IsNaval) return;
            c.LastOrderPhrases = PhrasesOfOrder.TryGetValue(order, out var phrases) ? phrases : new int[0];
            c.LastOrderAt = now;
            CmdLog.Info("Ordre " + GameIds.OrderName(order) + " de " + c.Name + " (" + ServerConsole.Num(position.x) + ", "
                        + ServerConsole.Num(position.z) + ", lacet " + ServerConsole.Num(yaw) + ").");

            var line = c.Line;
            switch (order)
            {
                // [CODE] orderPosition / orderRotationY = position et cap Y du marqueur de ligne posé par l'officier (aperçu
                // DesktopBuilderBehaviour, cap initial = celui de l'officier ; UIHighCommandOrderPanelManager.HandlePlacingLineInput),
                // le serveur pose le marqueur exactement là (ServerHighCommandOrderManager._HandleOfficerFormLine). Le premier rang
                // se forme centré sur ce point, face à ce cap [TEST : le trait est bien perpendiculaire au cap et centré].
                case GameIds.HighCommandOrderType.OfficerFormLine: line.FormAt(position, yaw, now); break;
                case GameIds.HighCommandOrderType.OfficerMakeReady: line.Aim(now); break;
                case GameIds.HighCommandOrderType.OfficerFire: line.Fire(-1, now); break;
                case GameIds.HighCommandOrderType.OfficerFireAtWill: line.StartFireAtWill(now); break;
                case GameIds.HighCommandOrderType.OfficerCeaseFire: line.CeaseFire(now); break;
                case GameIds.HighCommandOrderType.OfficerCharge: line.Charge(ChargeTarget(officerId, position), now); break;
                case GameIds.HighCommandOrderType.OfficerBreakRankAndFollow: line.Follow(now); break;
                case GameIds.HighCommandOrderType.OfficerReinforce: Reply(officerId, LineManager.Reinforce(c, now)); break;
            }
        }

        /// <summary>Phrase vocale d'un joueur (OnPlayerShout).</summary>
        public static void OnShout(int playerId, int phrase, float now)
        {
            var c = LineManager.GetCommander(playerId);
            if (c == null || !c.HasLine)
            {
                // Officier sans ligne près d'une ligne sans officier : Follow ou StandGround la reprend (lot A, n° 3).
                if (phrase == GameIds.CharacterVoicePhrase.Follow || phrase == GameIds.CharacterVoicePhrase.StandGround)
                {
                    var p = Players.Get(playerId);
                    if (p != null) Reply(playerId, LineManager.TryTakeOver(p, phrase == GameIds.CharacterVoicePhrase.Follow, true, now));
                }
                // Déclencheur sans chat : Reinforce crié par un officier sans ligne lève une ligne par défaut.
                else if (phrase == GameIds.CharacterVoicePhrase.Reinforce) RaiseDefault(playerId);
                return;
            }
            if (c.Line.IsCrew || c.Line.IsNaval) return;
            if (now - c.LastOrderAt <= CommanderConfig.DedupWindow && System.Array.IndexOf(c.LastOrderPhrases, phrase) >= 0)
            {
                CmdLog.Info("Phrase " + GameIds.PhraseName(phrase) + " de " + c.Name + " ignorée (suit l'ordre du menu).");
                return;
            }

            var line = c.Line;
            // Cavalerie : Insult (raccourci du jeu) lance la charge ; l'infanterie la garde pour rang simple / double.
            if (line.IsCavalry && phrase == GameIds.CharacterVoicePhrase.Insult) phrase = GameIds.CharacterVoicePhrase.Charge;
            // Cavalerie : Retreat (cri de retraite) rallie l'escadron derrière l'officier, même en pleine charge.
            if (line.IsCavalry && phrase == GameIds.CharacterVoicePhrase.Retreat) phrase = GameIds.CharacterVoicePhrase.Follow;
            var customNoticeSent = false;
            switch (phrase)
            {
                case GameIds.CharacterVoicePhrase.Follow: line.Follow(now); break;
                case GameIds.CharacterVoicePhrase.Halt: line.Halt(now); break;
                case GameIds.CharacterVoicePhrase.ForwardMarch: line.March(line.Running, now); break;
                case GameIds.CharacterVoicePhrase.AtTheDouble:
                    if (line.Mode == LineMode.Marching) line.March(true, now);
                    else line.SetRunning(true);
                    break;
                case GameIds.CharacterVoicePhrase.FormColumn: line.Column(now); break;
                case GameIds.CharacterVoicePhrase.DoubleRank: line.SetRanks(2, now); break;
                case GameIds.CharacterVoicePhrase.SingleRank: line.SetRanks(1, now); break;
                // Insult : raccourci assignable dans les contrôles du jeu, sert de bascule rang simple / double.
                case GameIds.CharacterVoicePhrase.Insult: line.SetRanks(line.Ranks == 1 ? 2 : 1, now); break;
                // PatrioticCheer : raccourci du jeu (B par défaut), bascule suivre / halte.
                case GameIds.CharacterVoicePhrase.PatrioticCheer: ToggleFollow(c, playerId, now); break;
                case GameIds.CharacterVoicePhrase.CloseRanks: line.CloseRanks(now); break;
                // FixBayonet n'est dans aucun menu vocal : RemoveBayonet sert de bascule (et !baionnette dans le chat).
                case GameIds.CharacterVoicePhrase.RemoveBayonet: line.ToggleBayonet(now); break;
                case GameIds.CharacterVoicePhrase.GetDown: line.ToggleCrouch(now); break;
                case GameIds.CharacterVoicePhrase.TakeAim:
                case GameIds.CharacterVoicePhrase.MakeReady: line.Aim(now); break;
                case GameIds.CharacterVoicePhrase.FirstRankFire: line.Fire(0, now); break;
                case GameIds.CharacterVoicePhrase.SecondRankFire: line.Fire(1, now); break;
                case GameIds.CharacterVoicePhrase.Fire: line.Fire(-1, now); break;
                case GameIds.CharacterVoicePhrase.FireAtWill: line.StartFireAtWill(now); break;
                case GameIds.CharacterVoicePhrase.CeaseFire: line.CeaseFire(now); break;
                case GameIds.CharacterVoicePhrase.Charge: line.Charge(null, now); break;
                // Tenez bon : halte, et ralliement (moral) si le délai de recharge est passé.
                case GameIds.CharacterVoicePhrase.StandGround:
                    line.Halt(now);
                    if (LineManager.Rally(line, "StandGround de " + c.Name, now))
                    {
                        ReplyBilingual(playerId, "La ligne se rallie.", "The line is rallying.");
                        customNoticeSent = true;
                    }
                    break;
                case GameIds.CharacterVoicePhrase.Retreat: line.Retreat(now); break;
                // Carré (lot B, n° 7) : « Présentez armes », phrase d'exercice au mousquet que le mod n'utilisait pas.
                case GameIds.CharacterVoicePhrase.PresentArms:
                    if (!CommanderConfig.Square) return;
                    line.SquareOnOfficer(now);
                    break;
                case GameIds.CharacterVoicePhrase.Reinforce:
                    var reinforcementReply = LineManager.Reinforce(c, now);
                    if (!string.IsNullOrEmpty(reinforcementReply))
                    {
                        ReplyBilingual(playerId, reinforcementReply, TranslateReinforcement(reinforcementReply));
                        customNoticeSent = true;
                    }
                    break;
                default:
                    return;
            }
            if (!customNoticeSent) NotifyInteraction(playerId, phrase, line);
            CmdLog.Info("Phrase " + GameIds.PhraseName(phrase) + " de " + c.Name + " → ligne " + Line.ModeName(line.Mode) + ".");
        }

        /// <summary>
        /// Levée sans chat (joueurs console) : CMD:lignedefaut hommes de la classe par défaut, uniformes selon CMD:skin, dans les
        /// plafonds. Réponse en message privé ; rien si ce n'est pas un officier d'infanterie.
        /// </summary>
        private static void RaiseDefault(int playerId)
        {
            if (CommanderConfig.DefaultLineSize <= 0) return;
            var p = Players.Get(playerId);
            if (p == null || p.IsBot || !GameIds.IsInfantryOfficer(p.Class)) return;
            Reply(playerId, LineManager.Raise(p, CommanderConfig.DefaultLineSize, CommanderConfig.DefaultClass, -1));
        }

        /// <summary>
        /// Geste (émote) d'un joueur. Pour l'officier propriétaire d'une ligne : la ligne le suit en colonne, ou fait halte si
        /// elle le suit déjà (bascule). Un appui = une action (anti-rebond d'une seconde).
        /// </summary>
        public static void OnGesture(int playerId, int action, float now)
        {
            var c = LineManager.GetCommander(playerId);
            if (c == null || !c.HasLine || c.IsAi) return;
            if (LineManager.DebugEnabled) CmdLog.Info("Geste de " + c.Name + " : " + GameIds.ActionName(action) + " (" + action + ").");
            if (CommanderConfig.GestureOff) return;
            if (CommanderConfig.FollowGestures.Count > 0 && !CommanderConfig.FollowGestures.Contains(action)) return;
            ToggleFollow(c, playerId, now);
        }

        /// <summary>La ligne suit l'officier en colonne, ou fait halte si elle le suit déjà. Anti-rebond d'une seconde.</summary>
        private static void ToggleFollow(Commander c, int playerId, float now)
        {
            if (now - c.LastGestureAt < 1f) return;
            c.LastGestureAt = now;
            var line = c.Line;
            if (line.Following)
            {
                line.Halt(now);
                ReplyBilingual(playerId, "La ligne fait halte.", "The line is halting.");
            }
            else
            {
                line.Follow(now);
                ReplyBilingual(playerId, "La ligne vous suit.", "The line is following you.");
            }
        }

        /// <summary>Confirme en privé l'effet de l'interaction, dans les deux langues.</summary>
        private static void NotifyInteraction(int playerId, int phrase, Line line)
        {
            string fr;
            string en;
            switch (phrase)
            {
                case GameIds.CharacterVoicePhrase.Follow: fr = "La ligne vous suit."; en = "The line is following you."; break;
                case GameIds.CharacterVoicePhrase.Halt: fr = "La ligne fait halte."; en = "The line is halting."; break;
                case GameIds.CharacterVoicePhrase.ForwardMarch: fr = "La ligne avance."; en = "The line is advancing."; break;
                case GameIds.CharacterVoicePhrase.AtTheDouble: fr = "La ligne avance au pas de course."; en = "The line is moving at the double."; break;
                case GameIds.CharacterVoicePhrase.FormColumn: fr = "La ligne se forme en colonne."; en = "The line is forming a column."; break;
                case GameIds.CharacterVoicePhrase.DoubleRank: fr = "La ligne se forme sur deux rangs."; en = "The line is forming two ranks."; break;
                case GameIds.CharacterVoicePhrase.SingleRank: fr = "La ligne se forme sur un rang."; en = "The line is forming one rank."; break;
                case GameIds.CharacterVoicePhrase.Insult:
                    fr = line.Ranks == 1 ? "La ligne se forme sur un rang." : "La ligne se forme sur deux rangs.";
                    en = line.Ranks == 1 ? "The line is forming one rank." : "The line is forming two ranks.";
                    break;
                case GameIds.CharacterVoicePhrase.CloseRanks: fr = "Les bots resserrent les rangs."; en = "The bots are closing ranks."; break;
                case GameIds.CharacterVoicePhrase.RemoveBayonet: fr = "Les bots changent la position de leur baïonnette."; en = "The bots are changing their bayonet setting."; break;
                case GameIds.CharacterVoicePhrase.GetDown: fr = "Les bots changent de posture et s'accroupissent ou se relèvent."; en = "The bots are changing stance, crouching or standing."; break;
                case GameIds.CharacterVoicePhrase.TakeAim:
                case GameIds.CharacterVoicePhrase.MakeReady: fr = "Les bots prennent la visée."; en = "The bots are taking aim."; break;
                case GameIds.CharacterVoicePhrase.FirstRankFire: fr = "Le premier rang fait feu."; en = "The first rank is firing."; break;
                case GameIds.CharacterVoicePhrase.SecondRankFire: fr = "Le deuxième rang fait feu."; en = "The second rank is firing."; break;
                case GameIds.CharacterVoicePhrase.Fire: fr = "La ligne fait feu."; en = "The line is firing."; break;
                case GameIds.CharacterVoicePhrase.FireAtWill: fr = "Les bots tirent à volonté."; en = "The bots are firing at will."; break;
                case GameIds.CharacterVoicePhrase.CeaseFire: fr = "Les bots cessent le feu."; en = "The bots are ceasing fire."; break;
                case GameIds.CharacterVoicePhrase.Charge: fr = "Les bots chargent."; en = "The bots are charging."; break;
                case GameIds.CharacterVoicePhrase.StandGround: fr = "La ligne fait halte."; en = "The line is halting."; break;
                case GameIds.CharacterVoicePhrase.Retreat: fr = "La ligne se replie."; en = "The line is falling back."; break;
                case GameIds.CharacterVoicePhrase.PresentArms: fr = "Les bots forment le carré."; en = "The bots are forming square."; break;
                case GameIds.CharacterVoicePhrase.Reinforce: fr = "Renfort demandé pour votre ligne."; en = "Reinforcements requested for your line."; break;
                default: return;
            }
            ReplyBilingual(playerId, fr, en);
        }

        private static void ReplyBilingual(int playerId, string french, string english)
        {
            ServerConsole.Private(playerId, "FR : " + french + " | EN: " + english);
        }

        private static string TranslateReinforcement(string response)
        {
            if (response.EndsWith(" hommes en renfort arrivent par l'arrière."))
            {
                var count = response.Substring(0, response.IndexOf(' '));
                return count + " reinforcements are arriving from the rear.";
            }
            if (response.StartsWith("Renforts en pause")) return "Reinforcements are temporarily paused; try again shortly.";
            if (response.StartsWith("Renforts pas encore prêts")) return "Reinforcements are not ready yet; try again shortly.";
            if (response == "Pas de renforts : votre ligne est au complet.") return "No reinforcements: your line is at full strength.";
            if (response == "Pas de renforts : plafond de bots du serveur atteint.") return "No reinforcements: the server bot limit has been reached.";
            return "The reinforcement order could not be completed.";
        }

        private static void Reply(int playerId, string text)
        {
            if (!string.IsNullOrEmpty(text)) ServerConsole.Private(playerId, text);
        }

        /// <summary>Point visé par l'ordre de charge s'il est loin de l'officier, sinon null (droit devant la ligne).</summary>
        private static Vector3? ChargeTarget(int officerId, Vector3 orderPosition)
        {
            // Ordre sans point (roue d'ordres : position (0,0,0)) : droit devant la ligne.
            if (orderPosition == Vector3.zero) return null;
            var officer = Players.Get(officerId);
            if (officer == null || !officer.TryGetPosition(out var pos)) return null;
            return Line.Flat(orderPosition - pos).magnitude > PointedTargetDistance ? orderPosition : (Vector3?)null;
        }
    }
}
