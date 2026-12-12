using System.Text;
using UnityEngine;

namespace CommanderImmersion
{
    /// <summary>Petit carnet d'époque en haut à droite de l'écran : état de la ligne de l'officier, envoyé par Commander (CMD:carnet).</summary>
    public class CarnetFeature : Feature
    {
        // F9 : pas codée en dur dans le jeu ; F1 console, F10 CSG Realism, F11 ce mod.
        private const KeyCode FoldKey = KeyCode.F9;
        private const string FoldedKey = "CommanderImmersion.CarnetFolded";
        // Le serveur répète l'état toutes les 5 s : au-delà, il ne répond plus (ou carte en chargement).
        private const float Stale = 8f;

        private static readonly string[] Modes =
        {
            "En ligne", "En marche", "En colonne", "Suit l'officier", "Halte", "Charge !", "En fuite", "En carré",
        };
        private static readonly Color Paper = new Color(0.90f, 0.83f, 0.67f, 0.88f);
        private static readonly Color Ink = new Color(0.20f, 0.13f, 0.07f, 1f);

        private readonly GUIContent _title = new GUIContent("Carnet de l'officier");
        private readonly GUIContent _tab = new GUIContent("Carnet (F9)");
        private readonly GUIContent _body = new GUIContent();
        private bool _visible;
        private float _receivedAt;
        private bool _folded;

        private GUIStyle _titleStyle, _bodyStyle;
        private Font _font;
        private int _styledHeight;
        private int _measuredWidth;
        private bool _measure;
        private Rect _box, _border, _titleRect, _bodyRect, _rule;

        public override string Name => "carnet";

        public override void OnRound(string mapName, int attacker, int defender, int gameplayMode) =>
            _folded = PlayerPrefs.GetInt(FoldedKey, 0) == 1;

        public override void OnServerData(string data)
        {
            if (!CarnetData.TryParse(data, out var d)) return;
            _visible = d.HasLine;
            if (!_visible) return;
            _receivedAt = Time.unscaledTime;
            var text = Describe(d);
            if (text == _body.text) return;
            _body.text = text;
            _measure = true;
        }

        private static string Describe(CarnetData d)
        {
            var sb = new StringBuilder();
            sb.Append("Effectif : ").Append(d.Alive).Append(" / ").Append(d.Alive + d.Losses);
            sb.Append("\nPertes : ").Append(d.Losses);
            if (d.Loaded >= 0) sb.Append("\nChargés : ").Append(d.Loaded);
            if (d.Reloading > 0) sb.Append("  (").Append(d.Reloading).Append(" rechargent)");
            if (d.Mode < Modes.Length) sb.Append("\nFormation : ").Append(Modes[d.Mode]);
            if (d.FireAtWill) sb.Append("\nFeu à volonté");
            if (d.Morale >= 0) sb.Append("\nMoral : ").Append(d.Morale).Append(" / 100");
            return sb.ToString();
        }

        public override void Tick()
        {
            if (!_visible) return;
            if (Time.unscaledTime - _receivedAt > Stale) { _visible = false; return; }
            if (!Input.GetKeyDown(FoldKey)) return;
            _folded = !_folded;
            _measure = true;
            PlayerPrefs.SetInt(FoldedKey, _folded ? 1 : 0);
        }

        public override void Gui()
        {
            if (!_visible || Event.current.type != EventType.Repaint) return;
            if (_styledHeight != Screen.height) BuildStyles();
            if (_measuredWidth != Screen.width) _measure = true;
            if (_measure) Measure();
            GUI.DrawTexture(_border, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Ink, 0f, 0f);
            GUI.DrawTexture(_box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Paper, 0f, 0f);
            _titleStyle.Draw(_titleRect, _folded ? _tab : _title, false, false, false, false);
            if (_folded) return;
            GUI.DrawTexture(_rule, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Ink, 0f, 0f);
            _bodyStyle.Draw(_bodyRect, _body, false, false, false, false);
        }

        private void BuildStyles()
        {
            _styledHeight = Screen.height;
            var size = Mathf.Max(11, Mathf.RoundToInt(Screen.height * 0.0155f));
            if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Georgia", size);
            _bodyStyle = new GUIStyle { font = _font, fontSize = size, wordWrap = false };
            _bodyStyle.normal.textColor = Ink;
            _titleStyle = new GUIStyle(_bodyStyle) { fontStyle = FontStyle.BoldAndItalic };
            _measure = true;
        }

        private void Measure()
        {
            _measure = false;
            _measuredWidth = Screen.width;
            var pad = Mathf.Round(Screen.height * 0.009f);
            var title = _titleStyle.CalcSize(_folded ? _tab : _title);
            var body = _folded ? Vector2.zero : _bodyStyle.CalcSize(_body);
            var width = Mathf.Max(title.x, body.x);
            var height = title.y + (_folded ? 0f : pad + body.y);
            _box = new Rect(Mathf.Floor(Screen.width - width - pad * 4f), pad * 2f, width + pad * 2f, height + pad * 2f);
            _border = new Rect(_box.x - 1f, _box.y - 1f, _box.width + 2f, _box.height + 2f);
            _titleRect = new Rect(_box.x + pad, _box.y + pad, width, title.y);
            _rule = new Rect(_titleRect.x, _titleRect.yMax + pad * 0.5f, width, 1f);
            _bodyRect = new Rect(_titleRect.x, _titleRect.yMax + pad, width, body.y);
        }

        public override void Clear()
        {
            _visible = false;
            if (_font != null) Object.Destroy(_font);
            _font = null;
            _styledHeight = 0;
        }
    }
}
