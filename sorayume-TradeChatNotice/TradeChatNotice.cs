using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ConVar;
using Newtonsoft.Json;

namespace Oxide.Plugins
{
    [Info("sorayume-TradeChatNotice", "mazurk4", "1.0.1")]
    [Description("Detects global chat about handing over, trading or selling items (en/ja/ko/zh/ru), privately reminds the speaker that global chat is logged, and posts a general notice to other players.")]
    public class TradeChatNotice : RustPlugin
    {
        // 返信に使う言語（言語ファイルもこの5つ）。
        private static readonly string[] Languages = { "en", "ja", "ko", "zh", "ru" };

        // 設定の上限（高頻度の OnPlayerChat で処理量が増えないようにする）。
        private const int MaxPatterns = 200;
        private const int MaxPatternLength = 300;
        private const double MaxCooldownSeconds = 86400;
        private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(50);

        // 照合するのは発言の先頭だけ（長い発言で照合の時間が延びないようにする）。
        private const int MaxCheckedLength = 256;

        // 照合の時間切れの警告は、ログがあふれないよう間隔を空ける。
        private const float TimeoutWarningInterval = 60f;

        // 発言がチャット欄に出た後に案内が届くよう、少し遅らせる。
        private const float NoticeDelaySeconds = 0.2f;

        // 本人への注意の言語判定に使う文字種。
        private static readonly Regex HangulRegex = new Regex("[\u1100-\u11FF\u3130-\u318F\uAC00-\uD7AF]", RegexOptions.Compiled);
        private static readonly Regex KanaRegex = new Regex("[\u3040-\u30FF\u31F0-\u31FF\uFF66-\uFF9F]", RegexOptions.Compiled);
        private static readonly Regex CyrillicRegex = new Regex("[\u0400-\u04FF]", RegexOptions.Compiled);
        private static readonly Regex HanRegex = new Regex("[\u3400-\u4DBF\u4E00-\u9FFF]", RegexOptions.Compiled);

        private PluginConfig config;
        private readonly List<Regex> detection = new List<Regex>();
        private readonly List<Regex> conditional = new List<Regex>();
        private readonly List<Regex> context = new List<Regex>();
        private readonly List<Regex> exclusion = new List<Regex>();

        // 本人への注意の最終時刻（切断時に削除するので、件数はオンライン人数まで）。
        private readonly Dictionary<ulong, float> lastPlayerNotice = new Dictionary<ulong, float>();
        private float lastBroadcast = float.NegativeInfinity;
        private float lastTimeoutWarning = float.NegativeInfinity;

        private const string DetectionName = "Detection patterns (regex)";
        private const string ConditionalName = "Conditional patterns (regex, need a context pattern)";
        private const string ContextName = "Context patterns (regex, for conditional patterns)";
        private const string ExclusionName = "Exclusion patterns (regex, removed before detection)";

        public class PluginConfig
        {
            [JsonProperty("Player notice cooldown (seconds)")]
            public double? PlayerCooldown;

            [JsonProperty("Broadcast cooldown (seconds)")]
            public double? BroadcastCooldown;

            // 単独で受け渡しとみなす言い回し。
            [JsonProperty(DetectionName)]
            public List<string> DetectionPatterns;

            // 日常会話でも使う言い回し。同じ発言に条件のパターン（物の語など）があるときだけ受け渡しとみなす。
            [JsonProperty(ConditionalName)]
            public List<string> ConditionalPatterns;

            [JsonProperty(ContextName)]
            public List<string> ContextPatterns;

            // 一致した部分を取り除いてから、上の3つを当てる。
            [JsonProperty(ExclusionName)]
            public List<string> ExclusionPatterns;

            public static PluginConfig CreateDefault()
            {
                return new PluginConfig
                {
                    PlayerCooldown = 60,
                    BroadcastCooldown = 600,
                    DetectionPatterns = new List<string>
                    {
                        // English
                        @"\bgiv(e|es|ing)\b|\bgimme\b",
                        @"\b(sell|sells|selling|trade|trades|trading|exchange)\b",
                        @"\bbuy\s+(from|off)\s+(you|u)\b|\bbuy\s+(your|ur)\b|\bsell\s+me\b",
                        @"\b(i'?ll|ill|i\s+will|i\s+can)\s+pay\b",
                        @"\b(anyone|any1|any\s+one|someone|somebody|anybody|who)\s+(want|wants|need|needs)\b",
                        @"\b(want|wanna|wana|need)s?\s+((my|our|your|ur|a|some|the|any)\s+)?(base|loot|stuff|guns?|aks?|items?|kits?|scrap|booms?|c4|rockets?|sulfur|charcoal|gp|l9|mp5|thompson|tommy|sar|m2|m249|l96)\b",
                        @"\bhand\s+((it|them)\s+)?over\b|\btake\s+(it|them)\s+over\b|\bshare\s+(me\s+)?(some\s+)?(loot|stuff|items?)\b|\ball\s+free\b",
                        @"\bleft\s+((the|my|all)\s+)?(stuff|loot)\s+(on|in|at)\b|\b(thanks?|thx|ty|thank\s+(u|you))\s+((u\s+)?guys\s+)?for\s+(the\s+)?(loot|stuff|items?|kits?|gear)\b",
                        // ドアコードの共有（拠点の受け渡し）
                        @"\b(door\s*)?code\s*(is\s*)?[:：]?\s*\d{4}\b|ドアコード.{0,4}[0-9０-９]{4}|(コード|パスコード|暗証番号)\s*[は:：]?\s*[0-9０-９]{4}|код\s*[:：]?\s*\d{4}|(비번|비밀번호|코드)\s*[:：]?\s*\d{4}|(密码|密碼)\s*[:：是]?\s*\d{4}",
                        // 日本語
                        @"あげ(る|ます|れ|よ|ちゃ|ても|たい|よう)",
                        @"(物資|資材|拠点|武器|硫黄|装備|アイテム).{0,8}(上げ|あげ|渡|譲|売)",
                        @"渡(す|し|せ)|譲(る|り|っ|渡)",
                        @"売って(ください|くれ|ほしい)|売ります|売買|買い取",
                        @"持って(い|行)って|持ってって|持ってく(?!る|れ)|好きに使って|恵ん",
                        @"余って(る|ます|い)|拠点ごと|(物資|資材|硫黄|武器|装備).{0,6}(あります|あるよ|残って|置いて)",
                        // 한국어
                        @"팝니다|팔아요|팔게|팔께|삽니다|판매|나눔|교환",
                        @"드림|드릴게|드릴께|드려요|드립니다|드릴려",
                        @"주실\s*분|줄\s*사람|필요한\s*사람|필요하신\s*분",
                        @"템\s*(주|드|줄|나눔)|(보내|넘겨|가져다|갖다)\s*(줄게|줄께|줄까|드릴게)",
                        // 中文
                        @"送你|送給|送给|送有缘|送有緣|送家|送基地|留给|留給|全给你|全給你|都给你|都給你",
                        @"换吗|換嗎|换不换|換不換|有人要|谁要|誰要|来拿|來拿|去拿|需要什么|需要什麼|要啥|啥东西|啥東西|缺东西|缺東西|缺什么|缺什麼|有啥要",
                        @"卖|賣|收购|收購|(硫磺|硫|铁|鐵|石头|石頭|木头|木頭|废料|廢料|炸药|炸藥|枪|槍|布)换",
                        // Русский
                        @"отда(м|ю|ёшь|ешь|дим)|раздаю|раздам|раздача|подарю|дарю|заб(ери|ерите|ирай|рать)|тво(й|и|ё|ю)\s+(калаш|ак|лут|вещи|шмот|ресы|ресурсы)",
                        @"прода(м|ю|ет|ёт|ешь|ёшь)|куплю|обмен|меняю",
                        @"(база|пушки|лут|оружие|ресы|ресурсы|сера|калаш|ак)\s+нужн|нужн[аыо]\s+(база|пушки|лут|оружие|ресы|ресурсы|сера|калаш|ак)|кому\s+нужн",
                        @"лут\s+есть|получит\s+базу"
                    },
                    ConditionalPatterns = new List<string>
                    {
                        // English
                        @"\bfree\b",
                        @"\b(u|you|you\s+guys|ya|yall)\s+(want|wants|need|needs)\b",
                        @"\bneed\s+\d+\b|\bgave\b|\bgiven\b",
                        // 日本語
                        @"(?<!て)(ください|下さい)",
                        @"(?<!て)(ほしい|欲しい)",
                        @"(いる|要る|いります|要ります)か?\s*[?？]",
                        // 中文
                        @"给你|給你|给我|給我|要吗|要嗎|要么|要麼|要不要|送了|有.{0,8}(吗|嗎)",
                        // 日本語
                        @"返(す|し|せ)"
                    },
                    ContextPatterns = new List<string>
                    {
                        // English: 物の語・グリッドの座標・アイテムの絵文字
                        @"\b(base|loot|stuff|something|anything|items?|kits?|gear|guns?|weapons?|aks?|lr|mp5|thompson|tommy|sar|m2|m249|l96|l9|bolt|c4|rockets?|booms?|explosives?|satchels?|ammo|bullets?)\b",
                        @"\b(sulfur|sulfer|sulphur|sulufr|gp|gunpowder|charcoal|scrap|metal|hqm|frags|wood|stone|cloth|doors?|bags?|blueprints?|books?|keys?|cards?|armou?r|facemask|heli|boat)\b",
                        @"\b[a-z]\d{1,2}\b|:[a-z]+\.[a-z0-9.]+:",
                        // 日本語: 物の語と、人を募る言い方
                        @"物資|資材|拠点|武器|装備|アイテム|硫黄|鉄|高品質|布|木材|石|弾|銃|ロケット|C4|爆薬|爆弾|火炎瓶|AK|ヘリ|カギ|鍵|扉|ドア|寝袋|設計図|スクラップ|ジャックハンマー|チェーンソー|アクセラ|キット",
                        @"(欲しい|ほしい)(人|ひと|方|かた|もの|物|の)|要る(人|ひと|方|かた)|何(が|か)(欲しい|ほしい|いる)|どのくらい|いくつ|何個|何枚",
                        // 中文
                        @"东西|東西|物资|物資|装备|裝備|资源|資源|武器|枪|槍|子弹|子彈|弹|彈|炸药|炸藥|爆炸物|火箭|蛋|硫磺|硫|铁|鐵|石头|石頭|木头|木頭|废料|廢料|布|我家|你家|基地|房子|床|睡袋|书|書|图纸|圖紙|汤米|湯米|一发|一發|一把|几个|幾個|多少"
                    },
                    ExclusionPatterns = new List<string>
                    {
                        // English
                        @"\bgive\s+up\b|\bfeel\s+free\b",
                        @"\bfree\s+(crates?|drops?|twitch)\b|\btwitch\s+drops?\b",
                        @"\b(need|want)s?\s+to\b",
                        @"\b(need|want)s?\s+(a\s+)?(team|teammates?|temmate|help|revenge)\b",
                        @"\bwhatever\s+(you|u)\s+(want|need)\b|\bwhy\s+(do\s+)?(you|u)\s+(want|need)\b",
                        @"\bgive\s+(me|us|him|her|them|it)\s+(a\s+)?(tehnical|technical|chance|break|sec|second|minute|min|moment|try|shot|hand|call|hint)\b",
                        @"\bgive\s+(me\s+)?(your\s+)?(location|coords?|grid|position|name)\b|\b(don'?t|dont)\s+give\s+a\b",
                        // 過去の出来事についての質問・非難
                        @"\b(did|didn'?t|didnt|does|doesn'?t)\s+(he|she|they|you|u|i|we)\s+give\b|\b(was|were)\s+giving\b",
                        // 日本語（「〜した人いる？」は人を探す質問、「〜にいる？」は居場所、レベル上げ）
                        @"(た|だ|てる|ている)\s*(人|ひと|やつ|奴)\s*(まだ)?\s*(いる|いますか|いない)",
                        @"(に|で)\s*(まだ)?\s*(いる|います)か?",
                        @"(レベル|れべる|lv|声|手|音量)\s*を?\s*(あげ|上げ)",
                        // 한국어（敬語の「〜して差し上げる」、自動販売機）
                        @"(알려|말씀|도와|설명해|확인해|안내해|보여|열어)\s*(드림|드릴|드려|드립)|판매기",
                        // 中文（スラング・「サーバーを変える」）
                        @"给我干|給我幹|给你(说|讲|看)|給你(說|講|看)|换服|換服",
                        @"白给|白給|送人头|送人頭|送死|卖萌|賣萌|卖队友|賣隊友|出卖|出賣|送你(上路|回家|去死|归西|歸西)",
                        // Русский（「迎えに来て」）
                        @"заб(ери|ерите|ирай|рать)\s+меня"
                    }
                };
            }

            // 誤りがあれば最初の1件を返す。null なら正しい。
            public string Validate()
            {
                string error = ValidateCooldown(PlayerCooldown, "Player notice cooldown (seconds)")
                    ?? ValidateCooldown(BroadcastCooldown, "Broadcast cooldown (seconds)")
                    ?? ValidatePatterns(DetectionPatterns, DetectionName)
                    ?? ValidatePatterns(ConditionalPatterns, ConditionalName)
                    ?? ValidatePatterns(ContextPatterns, ContextName)
                    ?? ValidatePatterns(ExclusionPatterns, ExclusionName);
                if (error == null && DetectionPatterns.Count == 0 && ConditionalPatterns.Count == 0)
                    error = "both \"" + DetectionName + "\" and \"" + ConditionalName + "\" are empty";
                if (error == null && ConditionalPatterns.Count > 0 && ContextPatterns.Count == 0)
                    error = "\"" + ContextName + "\" is empty but \"" + ConditionalName + "\" is not";
                return error;
            }

            private static string ValidateCooldown(double? value, string name)
            {
                if (value == null) return "\"" + name + "\" is missing";
                if (double.IsNaN(value.Value) || value.Value < 0 || value.Value > MaxCooldownSeconds)
                    return "\"" + name + "\" must be 0-" + MaxCooldownSeconds;
                return null;
            }

            private static string ValidatePatterns(List<string> patterns, string name)
            {
                if (patterns == null) return "\"" + name + "\" is missing";
                if (patterns.Count > MaxPatterns) return "\"" + name + "\" has more than " + MaxPatterns + " patterns";
                foreach (string pattern in patterns)
                {
                    if (string.IsNullOrWhiteSpace(pattern)) return "\"" + name + "\" has an empty pattern";
                    if (pattern.Length > MaxPatternLength) return "\"" + name + "\" has a pattern longer than " + MaxPatternLength + " characters";
                    try
                    {
                        Compile(pattern);
                    }
                    catch (ArgumentException ex)
                    {
                        return "\"" + name + "\" has an invalid pattern " + pattern + " (" + ex.Message + ")";
                    }
                }
                return null;
            }
        }

        private static Regex Compile(string pattern) =>
            new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);

        private static void CompileAll(List<string> patterns, List<Regex> into)
        {
            into.Clear();
            if (patterns == null)
                return;
            foreach (string pattern in patterns)
                into.Add(Compile(pattern));
        }

        // -------------------------------------------------------------------
        // 設定（欠損・不正値・破損時はファイルを書き換えず、検出を停止する）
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
            CompileAll(config?.DetectionPatterns, detection);
            CompileAll(config?.ConditionalPatterns, conditional);
            CompileAll(config?.ContextPatterns, context);
            CompileAll(config?.ExclusionPatterns, exclusion);
            if (config == null)
                PrintError("Trade chat notices are disabled until the config is fixed: " + error + ". The file was not modified.");
        }

        protected override void SaveConfig()
        {
            if (config != null)
                Config.WriteObject(config, true);
        }

        // -------------------------------------------------------------------
        // メッセージ（文言はサーバーに合わせて言語ファイルで書き換える前提）
        // -------------------------------------------------------------------
        protected override void LoadDefaultMessages()
        {
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Notice.Player"] = "<color=#ffaa00>[Notice]</color> Handing over, trading or selling items to other players may break the server rules (teaming). Global chat is logged and can be reviewed by the admins.",
                ["Notice.Broadcast"] = "<color=#ffaa00>[Notice]</color> Handing over or trading items between players may break the server rules. Please check the rules first."
            }, this, "en");
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Notice.Player"] = "<color=#ffaa00>[注意]</color> 他のプレイヤーとの物資の受け渡し・取引・売買は、サーバールール（チーミング）に反する場合があります。グローバルチャットは記録されており、管理者が確認できます。",
                ["Notice.Broadcast"] = "<color=#ffaa00>[注意]</color> プレイヤー間の物資の受け渡しや取引は、サーバールールに反する場合があります。事前にルールをご確認ください。"
            }, this, "ja");
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Notice.Player"] = "<color=#ffaa00>[안내]</color> 다른 플레이어에게 아이템을 넘기거나 거래·판매하는 것은 서버 규칙(티밍)에 위반될 수 있습니다. 전체 채팅은 기록되며 관리자가 확인할 수 있습니다.",
                ["Notice.Broadcast"] = "<color=#ffaa00>[안내]</color> 플레이어 간 아이템 전달이나 거래는 서버 규칙에 위반될 수 있습니다. 먼저 규칙을 확인해 주세요."
            }, this, "ko");
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Notice.Player"] = "<color=#ffaa00>[提示]</color> 向其他玩家赠送、交易或出售物资可能违反服务器规则（组队）。全局聊天会被记录，管理员可以查看。",
                ["Notice.Broadcast"] = "<color=#ffaa00>[提示]</color> 玩家之间赠送或交易物资可能违反服务器规则，请先确认规则。"
            }, this, "zh");
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Notice.Player"] = "<color=#ffaa00>[Внимание]</color> Передача, обмен или продажа предметов другим игрокам может нарушать правила сервера (тиминг). Глобальный чат записывается и может быть проверен администрацией.",
                ["Notice.Broadcast"] = "<color=#ffaa00>[Внимание]</color> Передача или обмен предметами между игроками может нарушать правила сервера. Пожалуйста, сначала ознакомьтесь с правилами."
            }, this, "ru");
        }

        // -------------------------------------------------------------------
        // 判定
        // -------------------------------------------------------------------

        // 一致した検出パターンを返す。一致しなければ null。
        private string FindMatch(string message)
        {
            if (config == null || string.IsNullOrWhiteSpace(message))
                return null;
            try
            {
                string text = message.Length > MaxCheckedLength ? message.Substring(0, MaxCheckedLength) : message;
                foreach (Regex regex in exclusion)
                    text = regex.Replace(text, " ");
                foreach (Regex regex in detection)
                {
                    if (regex.IsMatch(text))
                        return regex.ToString();
                }
                foreach (Regex regex in conditional)
                {
                    if (!regex.IsMatch(text))
                        continue;
                    foreach (Regex word in context)
                    {
                        if (word.IsMatch(text))
                            return regex + " + " + word;
                    }
                    // 条件の語はどの条件付きパターンでも同じなので、1つ確かめれば十分。
                    break;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (now - lastTimeoutWarning >= TimeoutWarningInterval)
                {
                    lastTimeoutWarning = now;
                    PrintWarning("A pattern timed out; the message was treated as not matching. Simplify the patterns in the config.");
                }
            }
            return null;
        }

        // Oxide の言語設定（ja、zh-CN、/lang の zh など）を5つの言語にまとめる。ほかは英語。
        private string PlayerLanguage(string userId)
        {
            string code = (lang.GetLanguage(userId) ?? "en").ToLowerInvariant();
            if (code.StartsWith("zh")) return "zh";
            foreach (string supported in Languages)
            {
                if (code == supported || code.StartsWith(supported + "-"))
                    return supported;
            }
            return "en";
        }

        // 本人への注意は発言の文字種で言語を決める。ラテン文字などは本人の言語設定に従う。
        private string MessageLanguage(string message, string userId)
        {
            string setting = PlayerLanguage(userId);
            if (HangulRegex.IsMatch(message)) return "ko";
            if (KanaRegex.IsMatch(message)) return "ja";
            if (CyrillicRegex.IsMatch(message)) return "ru";
            // 漢字だけの発言は日本語の設定なら日本語、それ以外は中国語。
            if (HanRegex.IsMatch(message)) return setting == "ja" ? "ja" : "zh";
            return setting;
        }

        // -------------------------------------------------------------------
        // チャット検知（グローバルのみ。発言は止めない）
        // -------------------------------------------------------------------
        private object OnPlayerChat(BasePlayer player, string message, Chat.ChatChannel channel)
        {
            if (player == null || channel != Chat.ChatChannel.Global)
                return null;
            string match = FindMatch(message);
            if (match == null)
                return null;

            float now = UnityEngine.Time.realtimeSinceStartup;
            float last;
            bool notifyPlayer = !lastPlayerNotice.TryGetValue(player.userID, out last) || now - last >= config.PlayerCooldown.Value;
            bool broadcast = now - lastBroadcast >= config.BroadcastCooldown.Value;
            string playerSkipped = notifyPlayer ? null : "cooldown, " + Remaining(config.PlayerCooldown.Value - (now - last)) + " left";
            string broadcastSkipped = broadcast ? null : "cooldown, " + Remaining(config.BroadcastCooldown.Value - (now - lastBroadcast)) + " left";
            if (notifyPlayer) lastPlayerNotice[player.userID] = now;
            if (broadcast) lastBroadcast = now;
            // 送った結果をサーバーのログに残す（発言の本文・名前・ID は書かない。検出したときだけ）。
            string matched = "Trade chat matched (" + Shorten(match) + "): ";
            if (!notifyPlayer && !broadcast)
            {
                Puts(matched + "player notice skipped (" + playerSkipped + "), broadcast skipped (" + broadcastSkipped + ").");
                return null;
            }

            string playerLanguage = MessageLanguage(message, player.UserIDString);
            ulong speaker = player.userID;
            timer.Once(NoticeDelaySeconds, () =>
            {
                string playerResult = playerSkipped != null ? "skipped (" + playerSkipped + ")" : "not sent (speaker left)";
                if (notifyPlayer && player != null && player.IsConnected)
                {
                    SendReply(player, lang.GetMessageByLanguage("Notice.Player", this, playerLanguage));
                    playerResult = "sent (" + playerLanguage + ")";
                }
                string broadcastResult = "skipped (" + broadcastSkipped + ")";
                if (broadcast)
                {
                    int sent = 0;
                    foreach (BasePlayer other in BasePlayer.activePlayerList)
                    {
                        if (other == null || !other.IsConnected || other.userID == speaker)
                            continue;
                        SendReply(other, lang.GetMessageByLanguage("Notice.Broadcast", this, PlayerLanguage(other.UserIDString)));
                        sent++;
                    }
                    broadcastResult = "sent to " + sent + " player(s)";
                }
                Puts(matched + "player notice " + playerResult + ", broadcast " + broadcastResult + ".");
            });
            return null;
        }

        private static string Remaining(double seconds) => Math.Max(1, (int)Math.Ceiling(seconds)) + "s";

        // ログに書くパターンは長すぎないよう切り詰める。
        private static string Shorten(string pattern) => pattern.Length > 80 ? pattern.Substring(0, 80) + "..." : pattern;

        private void OnPlayerDisconnected(BasePlayer player, string reason)
        {
            if (player != null)
                lastPlayerNotice.Remove(player.userID);
        }

        // -------------------------------------------------------------------
        // 判定の確認（サーバーコンソール・RCON のみ。案内は送らない）
        // -------------------------------------------------------------------
        [ConsoleCommand("tradechat.test")]
        private void TestCommand(ConsoleSystem.Arg arg)
        {
            if (arg.Connection != null)
                return;
            if (config == null)
            {
                arg.ReplyWith("TradeChatNotice is disabled: fix the config and reload.");
                return;
            }
            var words = new List<string>();
            for (int i = 0; i < 64 && arg.HasArgs(i + 1); i++)
                words.Add(arg.GetString(i));
            string text = string.Join(" ", words);
            if (text.Length == 0)
            {
                arg.ReplyWith("Usage: tradechat.test <chat text>");
                return;
            }
            string match = FindMatch(text);
            arg.ReplyWith(match == null
                ? "No match: " + text
                : "Match (" + MessageLanguage(text, null) + " notice for the speaker): " + match);
        }
    }
}
