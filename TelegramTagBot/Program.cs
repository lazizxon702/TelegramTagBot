// Program.cs - .NET 9 va Telegram.Bot 22.7.2 uchun
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

class Program
{
    private static readonly ConcurrentDictionary<long, ConcurrentDictionary<long, UserInfo>> ChatUsers = new();
    private static readonly ConcurrentDictionary<long, bool> StopFlags = new();

    record UserInfo(long Id, string? Username, string FirstName, string? LastName);

    static async Task Main(string[] args)
    {
        const string token = "8186629634:AAFM-pNuzYGicdotQG1ZA22YSen-SBtkurE"; // tokenni shu yerga yoz
        var bot = new TelegramBotClient(token);

        try
        {
            var me = await bot.GetMe();
            Console.WriteLine($"🤖 Bot: @{me.Username} ishga tushdi!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Token bilan muammo: {ex.Message}");
            return;
        }

        using var cts = new CancellationTokenSource();

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = Array.Empty<UpdateType>()
        };

        bot.StartReceiving(
            HandleUpdateAsync,
            HandlePollingErrorAsync,
            receiverOptions,
            cts.Token
        );

        Console.WriteLine("🚀 Bot ishlamoqda. To‘xtatish uchun Enter...");
        Console.ReadLine();
        cts.Cancel();

        // ========== Handlers ==========
        async Task HandleUpdateAsync(ITelegramBotClient client, Update update, CancellationToken token)
        {
            if (update.Type != UpdateType.Message) return;
            var msg = update.Message!;
            var chatId = msg.Chat.Id;

            ChatUsers.TryAdd(chatId, new ConcurrentDictionary<long, UserInfo>());

            // yangi a'zolarni saqlash
            if (msg.NewChatMembers is { } newMembers && newMembers.Length > 0)
            {
                foreach (var newMember in newMembers)
                {
                    if (newMember.IsBot) continue;
                    SaveUser(chatId, newMember);
                }
            }

            var from = msg.From;
            if (from is { } f && !f.IsBot)
                SaveUser(chatId, f);

            if (msg.Text is not { } text) return;

            // 🆕 Mention qilingan userlarni aniqlash va saqlash
            var mentions = Regex.Matches(text, @"@(\w+)");
            if (mentions.Count > 0)
            {
                foreach (Match mention in mentions)
                {
                    var username = mention.Groups[1].Value;
                    if (string.IsNullOrWhiteSpace(username)) continue;

                    if (!ChatUsers[chatId].Values.Any(u =>
                            string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)))
                    {
                        var tempUser = new UserInfo(0, username, username, null);
                        ChatUsers[chatId].TryAdd(DateTime.Now.Ticks, tempUser);
                        Console.WriteLine($"🆕 Yangi user saqlandi: @{username}");
                    }
                }
            }

            // komandalar
            if (text.StartsWith("/utag"))
            {
                StopFlags[chatId] = false;
                await HandleUtagCommand(client, chatId, token);
            }
            else if (text.StartsWith("/stoptag"))
            {
                StopFlags[chatId] = true;
                await client.SendMessage(chatId, "🛑 Taglash to‘xtatildi!", cancellationToken: token);
            }
        }

        async Task HandlePollingErrorAsync(ITelegramBotClient client, Exception exception, CancellationToken token)
        {
            var err = exception switch
            {
                ApiRequestException api => $"Telegram API xatolik: {api.ErrorCode} - {api.Message}",
                _ => exception.ToString()
            };
            Console.WriteLine(err);
        }

        // ========== Helpers ==========
        void SaveUser(long chatId, Telegram.Bot.Types.User user)
        {
            if (user.IsBot) return;
            var dict = ChatUsers.GetOrAdd(chatId, _ => new ConcurrentDictionary<long, UserInfo>());
            var info = new UserInfo(user.Id, user.Username, user.FirstName ?? "", user.LastName);
            dict.AddOrUpdate(user.Id, info, (k, v) => info);
        }

        async Task HandleUtagCommand(ITelegramBotClient client, long chatId, CancellationToken cancellationToken)
        {
            if (!ChatUsers.TryGetValue(chatId, out var users) || users.IsEmpty)
            {
                await client.SendMessage(chatId, "❗ Hech kim ro‘yxatda yo‘q.", cancellationToken: cancellationToken);
                return;
            }

            var userList = users.Values.OrderBy(u => u.Username == null).ThenBy(u => u.FirstName).ToList();
            await client.SendMessage(chatId, $"👥 Taglash boshlanmoqda. Topildi: {userList.Count}", cancellationToken: cancellationToken);

            string[] funnyWords =
            {
                "jonm ❤️", "qo‘shil 😎", "kornmi ketizmi 😂", "chiroyligim 💅",
                "bot join 🤖", "kel endi 🥳", "join qilmasang hafa bo‘laman 😢",
                "kattakon 😏", "bo‘l endi aktyor 🎭", "tezroq kir 🏃‍♂️"
            };

            var random = new Random();

            foreach (var u in userList)
            {
                if (StopFlags.GetValueOrDefault(chatId)) break;

                string randomWord = funnyWords[random.Next(funnyWords.Length)];
                string text;

                if (!string.IsNullOrWhiteSpace(u.Username))
                    text = $"@{u.Username} {randomWord}";
                else
                {
                    var name = System.Net.WebUtility.HtmlEncode(u.FirstName + (string.IsNullOrEmpty(u.LastName) ? "" : " " + u.LastName));
                    text = $@"<a href=""tg://user?id={u.Id}"">{name}</a> {randomWord}";
                }

                try
                {
                    await client.SendMessage(chatId, text, parseMode: ParseMode.Html, cancellationToken: cancellationToken);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Xabar yuborishda xatolik: {ex.Message}");
                }

                await Task.Delay(1200, cancellationToken); // Telegram limitdan oshmaslik uchun
            }

            await client.SendMessage(chatId, "✅ Taglash tugadi!", cancellationToken: cancellationToken);
        }
    }
}
