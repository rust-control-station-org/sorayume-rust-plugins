using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ConVar;
using Newtonsoft.Json;

namespace Oxide.Plugins
{
    [Info("sorayume-AutoReply", "mazurk4", "1.5.0")]
    [Description("Replies privately to chat words registered in the config (defaults: !vip, !discord, !kit, !rules, !admin) using Oxide lang files, and lists them with !help.")]
    public class AutoReply : RustPlugin
    {
        // 返信の言語キーは "Reply.<Message key>"。一覧の文言は "Help.*"。
        private const string ReplyPrefix = "Reply.";

        // 設定の上限（OnPlayerChat は辞書の参照だけで、一覧の長さもこれで抑える）。
        private const int MaxReplies = 50;
        private const int MaxTriggersPerEntry = 10;
        private const int MaxTriggerLength = 64;

        private static readonly Regex MessageKeyRegex = new Regex("^[A-Za-z0-9_]{1,32}$", RegexOptions.Compiled);

        // 1.4.0 までの返信。該当するキーが設定にあり、言語ファイルにまだ文言がない場合だけ書き込まれる。
        private static readonly Dictionary<string, string> DefaultRepliesEn = new Dictionary<string, string>
        {
            ["VIP"] = "<color=#55aaff>[VIP]</color> VIP includes queue skip and a special chat tag.",
            ["Discord"] = "<color=#7289da>[Discord]</color> Join our official Discord: https://discord.gg/yourserver",
            ["Kit"] = "<color=#ffaa00>[Kit]</color> Kit claims (!kit) are not supported on this server.",
            ["Rules"] = "<color=#ff5555>[Rules]</color> Please check the server rules on our official Discord.",
            ["Admin"] = "<color=#ff9955>[Admin]</color> The admin does not play on this server. If you need help, please open a support ticket on our official Discord."
        };

        private static readonly Dictionary<string, string> DefaultRepliesJa = new Dictionary<string, string>
        {
            ["VIP"] = "<color=#55aaff>[VIP]</color> VIPにはキュースキップとチャットの特別表示が含まれます。",
            ["Discord"] = "<color=#7289da>[Discord]</color> 公式Discordはこちら: https://discord.gg/yourserver",
            ["Kit"] = "<color=#ffaa00>[Kit]</color> 当サーバーにはキット機能（!kit）はありません。",
            ["Rules"] = "<color=#ff5555>[Rules]</color> サーバールールは公式Discordをご確認ください。",
            ["Admin"] = "<color=#ff9955>[Admin]</color> adminはサーバーでプレイすることはありません。御用の際は公式Discordからsupportチケットを発行してください。"
        };

        // 新しく追加したキーに文言がまだない場合の仮の返信。
        private const string PlaceholderEn = "<color=#aaaaaa>[Info]</color> No reply text has been set for this word yet.";
        private const string PlaceholderJa = "<color=#aaaaaa>[Info]</color> この言葉の返信文はまだ設定されていません。";

        private PluginConfig config;

        // 正規化したトリガー → 言語キー。設定が正しい場合だけ作る。
        private readonly Dictionary<string, string> replyKeys = new Dictionary<string, string>();
        private readonly HashSet<string> helpTriggers = new HashSet<string>();
        private readonly List<string> helpList = new List<string>();

        public class ReplyEntry
        {
            [JsonProperty("Triggers")]
            public List<string> Triggers;

            [JsonProperty("Message key")]
            public string MessageKey;
        }

        public class PluginConfig
        {
            [JsonProperty("Help triggers")]
            public List<string> HelpTriggers;

            [JsonProperty("Replies")]
            public List<ReplyEntry> Replies;

            public static PluginConfig CreateDefault()
            {
                return new PluginConfig
                {
                    HelpTriggers = new List<string> { "!help" },
                    Replies = new List<ReplyEntry>
                    {
                        new ReplyEntry { Triggers = new List<string> { "!vip" }, MessageKey = "VIP" },
                        new ReplyEntry { Triggers = new List<string> { "!discord" }, MessageKey = "Discord" },
                        new ReplyEntry { Triggers = new List<string> { "!kit" }, MessageKey = "Kit" },
                        new ReplyEntry { Triggers = new List<string> { "!rules" }, MessageKey = "Rules" },
                        new ReplyEntry { Triggers = new List<string> { "!admin", "@admin", "admin" }, MessageKey = "Admin" }
                    }
                };
            }

            // 誤りがあれば最初の1件を返す。null なら正しい。
            public string Validate()
            {
                if (HelpTriggers == null) return "\"Help triggers\" is missing";
                if (Replies == null) return "\"Replies\" is missing";
                if (HelpTriggers.Count > MaxTriggersPerEntry) return "\"Help triggers\" has more than " + MaxTriggersPerEntry + " words";
                if (Replies.Count > MaxReplies) return "\"Replies\" has more than " + MaxReplies + " entries";

                var seenTriggers = new HashSet<string>();
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string trigger in HelpTriggers)
                {
                    string error = ValidateTrigger(trigger, seenTriggers, "\"Help triggers\"");
                    if (error != null) return error;
                }
                for (int i = 0; i < Replies.Count; i++)
                {
                    string where = "\"Replies\" entry " + (i + 1);
                    ReplyEntry entry = Replies[i];
                    if (entry == null) return where + " is empty";
                    if (entry.MessageKey == null) return where + ": \"Message key\" is missing";
                    if (!MessageKeyRegex.IsMatch(entry.MessageKey))
                        return where + ": \"Message key\" must be 1-32 letters, digits or _ (" + entry.MessageKey + ")";
                    if (!seenKeys.Add(entry.MessageKey)) return where + ": \"Message key\" " + entry.MessageKey + " is used twice";
                    if (entry.Triggers == null || entry.Triggers.Count == 0) return where + ": \"Triggers\" is missing or empty";
                    if (entry.Triggers.Count > MaxTriggersPerEntry) return where + ": \"Triggers\" has more than " + MaxTriggersPerEntry + " words";
                    foreach (string trigger in entry.Triggers)
                    {
                        string error = ValidateTrigger(trigger, seenTriggers, where);
                        if (error != null) return error;
                    }
                }
                return null;
            }

            private static string ValidateTrigger(string trigger, HashSet<string> seen, string where)
            {
                string normalized = Normalize(trigger);
                if (string.IsNullOrEmpty(normalized)) return where + ": a trigger is empty";
                if (normalized.Length > MaxTriggerLength) return where + ": \"" + trigger + "\" is longer than " + MaxTriggerLength + " characters";
                // Oxide は / で始まる発言をチャットコマンドとして扱い、< > はフックの前にエスケープするため一致しない。
                if (normalized.StartsWith("/")) return where + ": \"" + trigger + "\" starts with / (chat commands never reach this plugin)";
                if (normalized.IndexOf('<') >= 0 || normalized.IndexOf('>') >= 0) return where + ": \"" + trigger + "\" contains < or >";
                if (!seen.Add(normalized)) return where + ": \"" + trigger + "\" is registered twice";
                return null;
            }
        }

        // 前後の空白を削除し、大文字小文字を無視する。
        private static string Normalize(string text) => text?.Trim().ToLowerInvariant();

        // -------------------------------------------------------------------
        // 設定（欠損・不正値・破損時はファイルを書き換えず、返信を停止する）
        // Oxide は LoadConfig の後に LoadDefaultMessages を呼ぶ。
        // -------------------------------------------------------------------
        protected override void LoadDefaultConfig()
        {
            config = PluginConfig.CreateDefault();
        }

        protected override void LoadConfig()
        {
            base.LoadConfig();
            PluginConfig loaded = null;
            string error;
            try
            {
                loaded = Config.ReadObject<PluginConfig>();
                error = loaded == null ? "config is empty" : loaded.Validate();
            }
            catch (Exception ex)
            {
                error = "config could not be read (" + ex.Message + ")";
            }
            config = error == null ? loaded : null;
            BuildLookup();
            if (error != null)
                PrintError("Auto replies are disabled until the config is fixed: " + error + ". The config and lang files were not modified.");
        }

        protected override void SaveConfig()
        {
            if (config != null)
                Config.WriteObject(config, true);
        }

        private void BuildLookup()
        {
            replyKeys.Clear();
            helpTriggers.Clear();
            helpList.Clear();
            if (config == null)
                return;
            foreach (string trigger in config.HelpTriggers)
                helpTriggers.Add(Normalize(trigger));
            foreach (ReplyEntry entry in config.Replies)
            {
                foreach (string trigger in entry.Triggers)
                    replyKeys[Normalize(trigger)] = ReplyPrefix + entry.MessageKey;
                // 一覧には各エントリーの先頭のトリガーだけを載せる。
                helpList.Add(entry.Triggers[0].Trim());
            }
        }

        // -------------------------------------------------------------------
        // 言語ファイルの初期化
        // Oxide は登録しなかったキーを言語ファイルから削除するため、設定にあるキーをすべて登録する。
        // 設定が壊れている場合は、編集済みの文言を消さないよう何も登録しない。
        // -------------------------------------------------------------------
        protected override void LoadDefaultMessages()
        {
            if (config == null)
                return;
            RegisterLanguage("en", DefaultRepliesEn, PlaceholderEn,
                "<color=#aaaaaa>[Help]</color> Chat words you can use: {0}",
                "<color=#aaaaaa>[Help]</color> No chat words are registered.");
            RegisterLanguage("ja", DefaultRepliesJa, PlaceholderJa,
                "<color=#aaaaaa>[Help]</color> 使えるチャットワード: {0}",
                "<color=#aaaaaa>[Help]</color> 登録されているチャットワードはありません。");
        }

        private void RegisterLanguage(string code, Dictionary<string, string> defaults, string placeholder, string helpListText, string helpEmptyText)
        {
            Dictionary<string, string> existing = lang.GetMessages(code, this);
            var messages = new Dictionary<string, string>
            {
                ["Help.List"] = helpListText,
                ["Help.Empty"] = helpEmptyText
            };
            var missing = new List<string>();
            foreach (ReplyEntry entry in config.Replies)
            {
                string key = ReplyPrefix + entry.MessageKey;
                string text;
                if (!defaults.TryGetValue(entry.MessageKey, out text))
                {
                    text = placeholder;
                    if (existing == null || !existing.ContainsKey(key))
                        missing.Add(key);
                }
                messages[key] = text;
            }
            lang.RegisterMessages(messages, this, code);
            if (missing.Count > 0)
                PrintWarning("No " + code + " reply text for " + string.Join(", ", missing) + ". A placeholder was added; edit oxide/lang/" + code + "/" + Name + ".json and reload.");
        }

        // -------------------------------------------------------------------
        // チャット検知
        // -------------------------------------------------------------------
        private object OnPlayerChat(
            BasePlayer player,
            string message,
            Chat.ChatChannel channel)
        {
            if (player == null || string.IsNullOrWhiteSpace(message) || config == null)
                return null;

            string trigger = Normalize(message);

            string reply;
            string langKey;
            if (helpTriggers.Contains(trigger))
            {
                reply = helpList.Count == 0
                    ? lang.GetMessage("Help.Empty", this, player.UserIDString)
                    : FormatHelp(lang.GetMessage("Help.List", this, player.UserIDString), string.Join(", ", helpList));
            }
            else if (replyKeys.TryGetValue(trigger, out langKey))
            {
                // プレイヤー本人の言語設定に応じたメッセージを取得
                reply = lang.GetMessage(langKey, this, player.UserIDString);
            }
            else
            {
                // 登録されていないメッセージなら通常チャットとして処理
                return null;
            }

            // コマンドを入力した本人だけに返信し、入力自体は通常チャットに表示させない
            SendReply(player, reply);
            return false;
        }

        // 言語ファイルの {0} が壊れていても例外にせず、文言の後ろに一覧を付ける。
        private static string FormatHelp(string text, string list)
        {
            try
            {
                return string.Format(text, list);
            }
            catch (FormatException)
            {
                return text + " " + list;
            }
        }
    }
}
