using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ConVar;
using Newtonsoft.Json;
using Oxide.Core.Libraries.Covalence;
using Oxide.Core.Plugins;
using UnityEngine;

namespace Oxide.Plugins
{
    [Info("sorayume-ChatLanguageFilter", "mazurk4", "1.4.0")]
    [Description("Restricts selected languages (Hangul, Vietnamese, Simplified/Traditional Chinese, Cyrillic, English) in global chat. Can be switched on/off and configured by console/RCON command.")]
    public class ChatLanguageFilter : RustPlugin
    {
        // Oxide がロード時に設定する（BetterChat がなければ null）。
#pragma warning disable 0649
        [PluginReference]
        private Plugin BetterChat;
#pragma warning restore 0649

        private const string PermAdmin = "chatlanguagefilter.admin";

        // BetterChat の CancelOptions.BetterChatAndDefault（BetterChat 側の表示と通常チャットの両方を止める）。
        private const int BetterChatCancelBoth = 2;

        // 制限対象として指定できる言語 ID（表示順）。
        // 設定ファイルの項目名は互換のため 1.3.0 のまま（cyrillic を含まない）。
        private static readonly string[] LanguageIds = { "ko", "vi", "zh-hans", "zh-hant", "cyrillic", "en" };

        // ハングル（字母・互換字母・拡張・音節・半角）。
        private static readonly Regex HangulRegex = new Regex(
            @"[ᄀ-ᇿ㄰-㆏ꥠ-꥿가-힯ힰ-퟿ﾠ-ￜ]",
            RegexOptions.Compiled);

        // ベトナム語に固有の文字（ă đ ơ ư、声調付きの文字、ホック・ドット記号）。
        // フランス語等と共通の â ê ô や à á 等は含めない。
        private static readonly Regex VietnameseRegex = new Regex(
            @"[ĂăĐđƠơƯưẠ-ỵ̃̉]",
            RegexOptions.Compiled);

        // 簡体字にだけ現れ、日本語の常用字形とも異なる字。日中共通の字（来・会・国 等）は含めない。
        private const string SimplifiedOnly =
            "们这说时个对为吗么还过门让给见东车长开问间关头进话认识该题现样经动发买卖钱爱听请谢" +
            "战团队杀枪弹线帮别网语谁难欢处";

        // 繁体字にだけ現れ、日本語の常用字形とも異なる字。日本語と共通の字（時・個・為 等）は含めない。
        private const string TraditionalOnly =
            "們說來對會嗎麼沒讓關樣經發賣錢聽裡戰團彈幫歡處寶聲體實點號傳學從邊覺讀變氣舊與爲臺雙歲區圖應當";

        private static readonly HashSet<char> SimplifiedChars = new HashSet<char>(SimplifiedOnly);
        private static readonly HashSet<char> TraditionalChars = new HashSet<char>(TraditionalOnly);

        private PluginConfig config;

        public class PluginConfig
        {
            [JsonProperty("Enabled")]
            public bool? Enabled;

            [JsonProperty("Restricted languages (ko, vi, zh-hans, zh-hant, en)")]
            public List<string> RestrictedLanguages;

            [JsonProperty("Debug mode (logs global chat messages)")]
            public bool? DebugMode;

            public static PluginConfig CreateDefault()
            {
                return new PluginConfig
                {
                    Enabled = true,
                    RestrictedLanguages = new List<string> { "ko" },
                    DebugMode = false
                };
            }

            public string Validate()
            {
                if (Enabled == null) return "\"Enabled\" is missing";
                if (RestrictedLanguages == null) return "\"Restricted languages (ko, vi, zh-hans, zh-hant, en)\" is missing";
                if (DebugMode == null) return "\"Debug mode (logs global chat messages)\" is missing";
                foreach (string id in RestrictedLanguages)
                {
                    if (NormalizeId(id) == null)
                        return "unknown language \"" + id + "\" (use " + string.Join(", ", LanguageIds) + ")";
                }
                return null;
            }
        }

        // -------------------------------------------------------------------
        // 設定（欠損・不正値・破損時はファイルを書き換えず、フィルターを停止する）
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
            if (error != null)
                PrintError("Chat filtering is disabled until the config is fixed: " + error + ". The file was not modified.");
        }

        protected override void SaveConfig()
        {
            if (config != null)
                Config.WriteObject(config, true);
        }

        // -------------------------------------------------------------------
        // メッセージ
        // -------------------------------------------------------------------
        protected override void LoadDefaultMessages()
        {
            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Restricted"] = "<color=#FF6666>[Chat Filter]</color> Due to repeated chat-related incidents, the use of {0} in global chat is temporarily restricted.",
                ["Language.ko"] = "Hangul characters",
                ["Language.vi"] = "Vietnamese",
                ["Language.zh-hans"] = "Simplified Chinese",
                ["Language.zh-hant"] = "Traditional Chinese",
                ["Language.cyrillic"] = "Cyrillic characters (Russian, Ukrainian, etc.)",
                ["Language.en"] = "English",
                ["NoPermission"] = "You do not have permission to use this command.",
                ["ConfigInvalid"] = "The ChatLanguageFilter config is invalid. Fix it and reload the plugin.",
                ["ConfigSaveFailed"] = "The setting was applied but could not be saved. It will revert after a reload.",
                ["On"] = "on",
                ["Off"] = "off",
                ["None"] = "none",
                ["Status"] = "Chat language filter: {0}. Restricted in global chat: {1}. Available: {2}",
                ["Enabled"] = "Chat language filter turned on. Restricted in global chat: {0}",
                ["Disabled"] = "Chat language filter turned off. All languages can be used in global chat.",
                ["Added"] = "Restricted languages updated: {0}",
                ["Removed"] = "Restricted languages updated: {0}",
                ["UnknownLanguage"] = "Unknown language: {0}. Available: {1}",
                ["UsageOnOff"] = "Usage: chatfilter.on / chatfilter.off (no arguments)",
                ["UsageAdd"] = "Usage: chatfilter.add <language> [language...]  Available: {0}",
                ["UsageRemove"] = "Usage: chatfilter.remove <language> [language...]  Available: {0}"
            }, this, "en");

            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Restricted"] = "<color=#FF6666>[Chat Filter]</color> 暴言やトラブルへの対策として、グローバルチャットでの{0}の送信を一時的に制限しています。",
                ["Language.ko"] = "ハングル文字",
                ["Language.vi"] = "ベトナム語",
                ["Language.zh-hans"] = "簡体字の中国語",
                ["Language.zh-hant"] = "繁体字の中国語",
                ["Language.cyrillic"] = "キリル文字（ロシア語・ウクライナ語など）",
                ["Language.en"] = "英語",
                ["NoPermission"] = "このコマンドを実行する権限がありません。",
                ["ConfigInvalid"] = "ChatLanguageFilter の設定が不正です。修正してからプラグインを再読み込みしてください。",
                ["ConfigSaveFailed"] = "設定は反映しましたが保存できませんでした。再読み込みすると元に戻ります。",
                ["On"] = "オン",
                ["Off"] = "オフ",
                ["None"] = "なし",
                ["Status"] = "チャット言語フィルター: {0}。グローバルチャットで制限中: {1}。指定可能: {2}",
                ["Enabled"] = "チャット言語フィルターをオンにしました。グローバルチャットで制限中: {0}",
                ["Disabled"] = "チャット言語フィルターをオフにしました。グローバルチャットですべての言語を使えます。",
                ["Added"] = "制限する言語を更新しました: {0}",
                ["Removed"] = "制限する言語を更新しました: {0}",
                ["UnknownLanguage"] = "不明な言語です: {0}。指定可能: {1}",
                ["UsageOnOff"] = "使用法: chatfilter.on / chatfilter.off（引数なし）",
                ["UsageAdd"] = "使用法: chatfilter.add <言語> [言語...]  指定可能: {0}",
                ["UsageRemove"] = "使用法: chatfilter.remove <言語> [言語...]  指定可能: {0}"
            }, this, "ja");

            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Restricted"] = "<color=#FF6666>[Chat Filter]</color> 반복되는 욕설 및 분쟁에 대한 대응으로 전체 채팅에서 {0} 사용을 일시적으로 제한하고 있습니다.",
                ["Language.ko"] = "한글",
                ["Language.vi"] = "베트남어",
                ["Language.zh-hans"] = "중국어 간체",
                ["Language.zh-hant"] = "중국어 번체",
                ["Language.cyrillic"] = "키릴 문자(러시아어, 우크라이나어 등)",
                ["Language.en"] = "영어",
                ["NoPermission"] = "이 명령을 사용할 권한이 없습니다.",
                ["ConfigInvalid"] = "ChatLanguageFilter 설정이 올바르지 않습니다. 수정한 뒤 플러그인을 다시 불러오세요.",
                ["ConfigSaveFailed"] = "설정은 적용되었지만 저장하지 못했습니다. 다시 불러오면 이전 상태로 돌아갑니다.",
                ["On"] = "켜짐",
                ["Off"] = "꺼짐",
                ["None"] = "없음",
                ["Status"] = "채팅 언어 필터: {0}. 전체 채팅 제한 대상: {1}. 지정 가능: {2}",
                ["Enabled"] = "채팅 언어 필터를 켰습니다. 전체 채팅 제한 대상: {0}",
                ["Disabled"] = "채팅 언어 필터를 껐습니다. 전체 채팅에서 모든 언어를 사용할 수 있습니다.",
                ["Added"] = "제한 언어를 변경했습니다: {0}",
                ["Removed"] = "제한 언어를 변경했습니다: {0}",
                ["UnknownLanguage"] = "알 수 없는 언어입니다: {0}. 지정 가능: {1}",
                ["UsageOnOff"] = "사용법: chatfilter.on / chatfilter.off (인수 없음)",
                ["UsageAdd"] = "사용법: chatfilter.add <언어> [언어...]  지정 가능: {0}",
                ["UsageRemove"] = "사용법: chatfilter.remove <언어> [언어...]  지정 가능: {0}"
            }, this, "ko");

            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Restricted"] = "<color=#FF6666>[Chat Filter]</color> Из-за повторяющихся конфликтов в чате сообщения в глобальном чате временно ограничены. Ограничено: {0}.",
                ["Language.ko"] = "хангыль",
                ["Language.vi"] = "вьетнамский язык",
                ["Language.zh-hans"] = "упрощённый китайский",
                ["Language.zh-hant"] = "традиционный китайский",
                ["Language.cyrillic"] = "кириллица (русский, украинский и др.)",
                ["Language.en"] = "английский язык",
                ["NoPermission"] = "У вас нет прав на использование этой команды.",
                ["ConfigInvalid"] = "Конфигурация ChatLanguageFilter неверна. Исправьте её и перезагрузите плагин.",
                ["ConfigSaveFailed"] = "Настройка применена, но не сохранена. После перезагрузки она будет отменена.",
                ["On"] = "вкл.",
                ["Off"] = "выкл.",
                ["None"] = "нет",
                ["Status"] = "Фильтр языков чата: {0}. Ограничено в глобальном чате: {1}. Доступно: {2}",
                ["Enabled"] = "Фильтр языков чата включён. Ограничено в глобальном чате: {0}",
                ["Disabled"] = "Фильтр языков чата выключен. В глобальном чате можно использовать любые языки.",
                ["Added"] = "Список ограниченных языков обновлён: {0}",
                ["Removed"] = "Список ограниченных языков обновлён: {0}",
                ["UnknownLanguage"] = "Неизвестный язык: {0}. Доступно: {1}",
                ["UsageOnOff"] = "Использование: chatfilter.on / chatfilter.off (без аргументов)",
                ["UsageAdd"] = "Использование: chatfilter.add <язык> [язык...]  Доступно: {0}",
                ["UsageRemove"] = "Использование: chatfilter.remove <язык> [язык...]  Доступно: {0}"
            }, this, "ru");

            lang.RegisterMessages(new Dictionary<string, string>
            {
                ["Restricted"] = "<color=#FF6666>[Chat Filter]</color> Через повторювані конфлікти в чаті повідомлення в глобальному чаті тимчасово обмежено. Обмежено: {0}.",
                ["Language.ko"] = "хангиль",
                ["Language.vi"] = "в'єтнамська мова",
                ["Language.zh-hans"] = "спрощена китайська",
                ["Language.zh-hant"] = "традиційна китайська",
                ["Language.cyrillic"] = "кирилиця (українська, російська тощо)",
                ["Language.en"] = "англійська мова",
                ["NoPermission"] = "У вас немає дозволу на використання цієї команди.",
                ["ConfigInvalid"] = "Конфігурація ChatLanguageFilter недійсна. Виправте її та перезавантажте плагін.",
                ["ConfigSaveFailed"] = "Налаштування застосовано, але не збережено. Після перезавантаження воно буде скасоване.",
                ["On"] = "увімк.",
                ["Off"] = "вимк.",
                ["None"] = "немає",
                ["Status"] = "Фільтр мов чату: {0}. Обмежено в глобальному чаті: {1}. Доступно: {2}",
                ["Enabled"] = "Фільтр мов чату увімкнено. Обмежено в глобальному чаті: {0}",
                ["Disabled"] = "Фільтр мов чату вимкнено. У глобальному чаті можна використовувати будь-які мови.",
                ["Added"] = "Список обмежених мов оновлено: {0}",
                ["Removed"] = "Список обмежених мов оновлено: {0}",
                ["UnknownLanguage"] = "Невідома мова: {0}. Доступно: {1}",
                ["UsageOnOff"] = "Використання: chatfilter.on / chatfilter.off (без аргументів)",
                ["UsageAdd"] = "Використання: chatfilter.add <мова> [мова...]  Доступно: {0}",
                ["UsageRemove"] = "Використання: chatfilter.remove <мова> [мова...]  Доступно: {0}"
            }, this, "uk");
        }

        private string Message(string key, string userId, params object[] args)
        {
            string text = lang.GetMessage(key, this, userId);
            return args.Length == 0 ? text : string.Format(text, args);
        }

        // -------------------------------------------------------------------
        // 初期化
        // -------------------------------------------------------------------
        private void Init()
        {
            permission.RegisterPermission(PermAdmin, this);
        }

        private void OnServerInitialized()
        {
            if (config == null)
                return;
            Puts($"Chat language filter {(config.Enabled == true ? "on" : "off")}; restricted: {DescribeIds(null, false)}; BetterChat detected: {BetterChat != null}.");
        }

        // -------------------------------------------------------------------
        // 通常チャット（BetterChat がない場合）
        // -------------------------------------------------------------------
        private object OnPlayerChat(BasePlayer player, string message, Chat.ChatChannel channel)
        {
            if (player == null || !IsActive())
                return null;

            if (config.DebugMode == true)
                Puts($"[OnPlayerChat] Player={player.UserIDString}, Channel={channel}, Message={message}");

            // BetterChat 導入時は OnBetterChat で判定する。
            if (BetterChat != null && BetterChat.IsLoaded)
                return null;

            if (channel != Chat.ChatChannel.Global)
                return null;

            string blocked = DetectRestricted(message);
            if (blocked == null)
                return null;

            SendReply(player, Restricted(player.UserIDString, blocked));
            LogBlocked(player.UserIDString, blocked);
            // 同じくチャットを止める AutoReply と同じ値を返し、フックの競合警告を避ける。
            return false;
        }

        // -------------------------------------------------------------------
        // BetterChat 連携
        // -------------------------------------------------------------------
        private object OnBetterChat(Dictionary<string, object> data)
        {
            if (data == null || !IsActive())
                return null;

            object value;
            IPlayer player = data.TryGetValue("Player", out value) ? value as IPlayer : null;
            if (player == null)
                return null;

            string message = data.TryGetValue("Message", out value) ? value as string : null;

            if (!data.TryGetValue("ChatChannel", out value) || value == null)
                return null;
            int channel;
            try
            {
                channel = Convert.ToInt32(value);
            }
            catch (Exception)
            {
                return null;
            }

            if (config.DebugMode == true)
                Puts($"[OnBetterChat] Player={player.Id}, Channel={channel}, Message={message}");

            if (channel != (int)Chat.ChatChannel.Global)
                return null;

            string blocked = DetectRestricted(message);
            if (blocked == null)
                return null;

            player.Reply(Restricted(player.Id, blocked));
            LogBlocked(player.Id, blocked);

            // BetterChat は CancelOption を自身の enum として読み戻すため、既存の値の型に合わせて設定する。
            object current;
            data.TryGetValue("CancelOption", out current);
            data["CancelOption"] = current is Enum
                ? Enum.ToObject(current.GetType(), BetterChatCancelBoth)
                : (object)BetterChatCancelBoth;
            return data;
        }

        // -------------------------------------------------------------------
        // 判定
        // -------------------------------------------------------------------
        private bool IsActive()
        {
            return config != null && config.Enabled == true && config.RestrictedLanguages.Count > 0;
        }

        private bool IsRestricted(string id)
        {
            foreach (string value in config.RestrictedLanguages)
            {
                if (NormalizeId(value) == id)
                    return true;
            }
            return false;
        }

        // 制限対象の言語が含まれていれば、その言語 ID（LanguageIds の順で最初のもの）を返す。
        private string DetectRestricted(string message)
        {
            if (string.IsNullOrEmpty(message))
                return null;
            string text = message;
            try
            {
                // 分解形（e + 結合記号）のベトナム語も合成済みの文字として判定する。
                text = message.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                // 不正なサロゲートを含む場合は元の文字列で判定する。
            }

            bool vietnamese = VietnameseRegex.IsMatch(text);
            foreach (string id in LanguageIds)
            {
                if (!IsRestricted(id))
                    continue;
                bool match;
                switch (id)
                {
                    case "ko": match = HangulRegex.IsMatch(text); break;
                    case "vi": match = vietnamese; break;
                    case "zh-hans": match = ContainsAny(text, SimplifiedChars); break;
                    case "zh-hant": match = ContainsAny(text, TraditionalChars); break;
                    case "cyrillic": match = ContainsCyrillicWord(text); break;
                    case "en": match = !vietnamese && IsMostlyEnglish(text); break;
                    default: match = false; break;
                }
                if (match)
                    return id;
            }
            return null;
        }

        private static bool ContainsAny(string text, HashSet<char> chars)
        {
            foreach (char c in text)
            {
                if (chars.Contains(c))
                    return true;
            }
            return false;
        }

        // キリル文字（基本・補助・拡張 A〜C）の文字が2文字以上続けば、ロシア語・ウクライナ語などの発言とみなす。
        // 1文字だけの場合は、顔文字の Д（例: (´Д｀)）を止めないため通す。
        private static bool ContainsCyrillicWord(string text)
        {
            int run = 0;
            foreach (char c in text)
            {
                bool cyrillic = char.IsLetter(c) && ((c >= '\u0400' && c <= '\u052F') || (c >= '\u1C80' && c <= '\u1C8F')
                    || (c >= '\u2DE0' && c <= '\u2DFF') || (c >= '\uA640' && c <= '\uA69F'));
                run = cyrillic ? run + 1 : 0;
                if (run >= 2)
                    return true;
            }
            return false;
        }

        // 文字（数字・記号・空白・絵文字を除く）の過半数が A-Z / a-z なら英語とみなす。
        private static bool IsMostlyEnglish(string text)
        {
            int letters = 0;
            int ascii = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsLetter(text, i))
                {
                    letters++;
                    char c = text[i];
                    if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                        ascii++;
                }
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
            }
            return ascii > 0 && ascii * 2 > letters;
        }

        private string Restricted(string userId, string id)
        {
            return Message("Restricted", userId, Message("Language." + id, userId));
        }

        private void LogBlocked(string userId, string id)
        {
            if (config.DebugMode == true)
                Puts($"[BLOCKED] Player={userId}, Language={id}");
        }

        // -------------------------------------------------------------------
        // 言語 ID
        // -------------------------------------------------------------------
        private static string NormalizeId(string value)
        {
            if (value == null)
                return null;
            string id = value.Trim().ToLowerInvariant();
            return Array.IndexOf(LanguageIds, id) >= 0 ? id : null;
        }

        private string DescribeIds(string userId, bool localized)
        {
            List<string> ids = LanguageIds.Where(IsRestricted).ToList();
            if (ids.Count == 0)
                return localized ? Message("None", userId) : "none";
            return string.Join(", ", ids.Select(id => localized ? id + " (" + Message("Language." + id, userId) + ")" : id));
        }

        private string Available()
        {
            return string.Join(", ", LanguageIds);
        }

        // -------------------------------------------------------------------
        // コンソールコマンド（サーバーコンソール・RCON・権限付き F1 コンソール）
        // -------------------------------------------------------------------
        private bool CanUse(ConsoleSystem.Arg arg, out string userId)
        {
            userId = null;
            if (arg.Connection != null)
            {
                BasePlayer player = arg.Player();
                userId = player?.UserIDString;
                if (player == null || !(player.IsAdmin || permission.UserHasPermission(player.UserIDString, PermAdmin)))
                {
                    arg.ReplyWith(Message("NoPermission", userId));
                    return false;
                }
            }
            if (config == null)
            {
                arg.ReplyWith(Message("ConfigInvalid", userId));
                return false;
            }
            return true;
        }

        private string Save(string reply, string userId)
        {
            try
            {
                SaveConfig();
            }
            catch (Exception ex)
            {
                PrintError("Could not save config: " + ex.Message);
                reply += "\n" + Message("ConfigSaveFailed", userId);
            }
            return reply;
        }

        private static string Actor(string userId)
        {
            return userId ?? "console";
        }

        [ConsoleCommand("chatfilter.status")]
        private void StatusCommand(ConsoleSystem.Arg arg)
        {
            string userId;
            if (!CanUse(arg, out userId))
                return;
            string state = Message(config.Enabled == true ? "On" : "Off", userId);
            arg.ReplyWith(Message("Status", userId, state, DescribeIds(userId, true), Available()));
        }

        [ConsoleCommand("chatfilter.on")]
        private void EnableCommand(ConsoleSystem.Arg arg)
        {
            SetEnabled(arg, true);
        }

        [ConsoleCommand("chatfilter.off")]
        private void DisableCommand(ConsoleSystem.Arg arg)
        {
            SetEnabled(arg, false);
        }

        private void SetEnabled(ConsoleSystem.Arg arg, bool enable)
        {
            string userId;
            if (!CanUse(arg, out userId))
                return;
            if (arg.HasArgs(1))
            {
                arg.ReplyWith(Message("UsageOnOff", userId));
                return;
            }
            config.Enabled = enable;
            Puts($"Chat language filter turned {(enable ? "on" : "off")} by {Actor(userId)}.");
            string reply = enable ? Message("Enabled", userId, DescribeIds(userId, true)) : Message("Disabled", userId);
            arg.ReplyWith(Save(reply, userId));
        }

        [ConsoleCommand("chatfilter.add")]
        private void AddCommand(ConsoleSystem.Arg arg)
        {
            ChangeLanguages(arg, true);
        }

        [ConsoleCommand("chatfilter.remove")]
        private void RemoveCommand(ConsoleSystem.Arg arg)
        {
            ChangeLanguages(arg, false);
        }

        private void ChangeLanguages(ConsoleSystem.Arg arg, bool add)
        {
            string userId;
            if (!CanUse(arg, out userId))
                return;
            if (!arg.HasArgs(1) || arg.HasArgs(LanguageIds.Length + 1))
            {
                arg.ReplyWith(Message(add ? "UsageAdd" : "UsageRemove", userId, Available()));
                return;
            }

            // すべての引数を検証してから反映する（一部だけ変更しない）。
            var ids = new List<string>();
            for (int i = 0; arg.HasArgs(i + 1); i++)
            {
                string raw = arg.GetString(i);
                string id = NormalizeId(raw);
                if (id == null)
                {
                    arg.ReplyWith(Message("UnknownLanguage", userId, raw, Available()));
                    return;
                }
                if (!ids.Contains(id))
                    ids.Add(id);
            }

            var updated = new List<string>();
            foreach (string id in LanguageIds)
            {
                bool current = IsRestricted(id);
                if (add ? current || ids.Contains(id) : current && !ids.Contains(id))
                    updated.Add(id);
            }
            config.RestrictedLanguages = updated;
            Puts($"Restricted languages set to [{string.Join(", ", updated)}] by {Actor(userId)}.");
            string reply = Message(add ? "Added" : "Removed", userId, DescribeIds(userId, true));
            arg.ReplyWith(Save(reply, userId));
        }
    }
}
