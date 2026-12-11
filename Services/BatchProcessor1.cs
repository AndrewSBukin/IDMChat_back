using FirebaseAdmin.Messaging;
using IDMChat.DTO;
using IDMChat.Hubs;
using IDMChat.Models;
using IDMChat.Utils;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Message = FirebaseAdmin.Messaging.Message;

namespace IDMChat.Services
{
    public class BatchProcessor<TTask> : BackgroundService where TTask : BaseTask
    {
        private readonly IBackgroundBatchQueue<TTask> _queue;
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<BatchProcessor<TTask>> _logger;
        private readonly List<TTask> _batch;
        private readonly TimeSpan _flushInterval;
        private readonly int _batchSize;

        public BatchProcessor(
            IBackgroundBatchQueue<TTask> queue,
            IServiceProvider serviceProvider,
            ILogger<BatchProcessor<TTask>> logger, IConfiguration configuration)
        {
            _queue = queue;
            _serviceProvider = serviceProvider;
            _logger = logger;

            logger.LogInformation($"BatchProcessor {typeof(TTask).Name} constructor started");

            _flushInterval = TimeSpan.FromSeconds(configuration.GetValue("PushNotifications:BatchFlushIntervalSeconds", 2));
            int configuredBatchSize = configuration.GetValue("PushNotifications:BatchSize", 100);
            _batchSize = Math.Min(configuredBatchSize, 500);
            _batch = new List<TTask>(_batchSize);

            _logger.LogInformation($"BatchProcessor {typeof(TTask).Name} constructor completed. FlushInterval: {_flushInterval}, BatchSize: {_batchSize}");
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation($"PushBatchProcessor {typeof(TTask).Name} started. Interval: {_flushInterval.TotalSeconds}s, Batch size: {_batchSize}");

            var enumerator = _queue.DequeueAllAsync(stoppingToken).GetAsyncEnumerator();

            try
            {
                var moveNextTask = enumerator.MoveNextAsync().AsTask();
                var lastFlushTime = DateTime.UtcNow;

                while (!stoppingToken.IsCancellationRequested)
                {
                    var timeUntilFlush = _flushInterval - (DateTime.UtcNow - lastFlushTime);
                    var timerDelay = timeUntilFlush > TimeSpan.Zero ? timeUntilFlush : TimeSpan.Zero;
                    var timerTask = Task.Delay(timerDelay, stoppingToken);

                    var completed = await Task.WhenAny(moveNextTask, timerTask);

                    if (completed == timerTask && !stoppingToken.IsCancellationRequested)
                    {
                        await timerTask; // Unwrap
                        if (_batch.Count > 0)
                        {
                            using var scope = _serviceProvider.CreateScope();
                            var processor = scope.ServiceProvider.GetRequiredService<IBatchProcessor<TTask>>();

                            await processor.ProcessBatchAsync(_batch, stoppingToken);
                            _queue.OnBatchConsumed(_batch.Count);
                            lastFlushTime = DateTime.UtcNow;
                        }
                        continue; // Don't process logs this iteration
                    }

                    if (completed == moveNextTask)
                    {
                        if (!await moveNextTask)
                        {
                            _logger.LogInformation("Push queue completed, shutting down");
                            break;
                        }
                        _batch.Add(enumerator.Current);

                        if (_batch.Count >= _batchSize)
                        {
                            using var scope = _serviceProvider.CreateScope();
                            var processor = scope.ServiceProvider.GetRequiredService<IBatchProcessor<TTask>>();

                            await processor.ProcessBatchAsync(_batch, stoppingToken);
                            _queue.OnBatchConsumed(_batch.Count);
                            lastFlushTime = DateTime.UtcNow;
                        }
                        moveNextTask = enumerator.MoveNextAsync().AsTask();
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("PushBatchProcessor stopping");
            }
            finally
            {
                try
                {
                    await enumerator.DisposeAsync();
                }
                catch (NotSupportedException)
                {
                    // Известная проблема - игнорируем
                    _logger.LogDebug("DisposeAsync not supported - ignoring");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error disposing enumerator");
                }
                using var scope = _serviceProvider.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<IBatchProcessor<TTask>>();

                await processor.ProcessBatchAsync(_batch, stoppingToken); // WTF??
                _queue.OnBatchConsumed(_batch.Count);
            }
        }
    }


    public interface IBatchProcessor<TTask> where TTask : BaseTask
    {
        Task ProcessBatchAsync(List<TTask> batch, CancellationToken ct);
    }

    public class BatchProcessor1 : IBatchProcessor<Task1>
    {
        private readonly ILogger<BatchProcessor1> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly ChatStateCache _chatCache;
        private readonly UserCache _userCache;

        public BatchProcessor1(ILogger<BatchProcessor1> logger, IServiceProvider serviceProvider, ChatStateCache chatCache, UserCache userCache)
        {
            try
            {
                _logger = logger;
                _serviceProvider = serviceProvider;
                _chatCache = chatCache;
                _userCache = userCache;

                logger.LogInformation("BatchProcessor1 constructor");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BatchProcessor1 constructor failed");
                throw;
            }
        }

        public async Task ProcessBatchAsync(List<Task1> _batch, CancellationToken ct)
        {
            if (_batch.Count == 0) return;

            var currentBatch = _batch.ToList();
            _batch.Clear();
            _logger.LogDebug($"my-debug ProcessBatchAsync batch size: {currentBatch.Count}");
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();

                await ProcessPushNotificationsAsync(currentBatch, db, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки пакета PUSH-уведомлений");
            }
        }

        private async Task ProcessPushNotificationsAsync(List<Task1> batchToSend, ChatDbContext db, CancellationToken ct)
        {
            // Будем собирать все сообщения, готовые к отправке на конкретные токены
            var fcmMessagesToSend = new List<Message>();
            // Список токенов на удаление, если Firebase вернет ошибку Unregistered
            //var deadTokens = new List<DeviceToken>();

            // Группируем по чатам, чтобы оптимизировать запросы к ConversationMembers
            var batchByConversations = batchToSend.GroupBy(x => x.ConversationId);

            foreach (var conversationGroup in batchByConversations)
            {
                var conversationId = conversationGroup.Key;

                // 1. Быстрый in-memory кэш чатов
                var cachedChat = await _chatCache.GetConversationAsync(conversationId);
                if (cachedChat == null) continue;

                // Собираем всех потенциальных получателей для ВСЕХ сообщений в этом чате из текущего батча
                var senderIds = conversationGroup.Select(x => x.SenderId).Distinct().ToList();
                var potentialRecipients = cachedChat.Members.Where(id => !senderIds.Contains(id)).ToList();
                if (!potentialRecipients.Any()) continue;

                // 4. Пачкой запрашиваем из базы настройки мьюта для участников этого чата
                var memberSettings = await db.ConversationMembers
                    .Where(cm => cm.ConversationId == conversationId && potentialRecipients.Contains(cm.UserId))
                    .Select(cm => new { cm.UserId, cm.IsMuted, cm.UnreadCount })
                    .ToDictionaryAsync(cm => cm.UserId, ct);

                // Обрабатываем каждое сообщение внутри этого чата
                foreach (var task in conversationGroup)
                {
                    // 2. Превью текста
                    string bodyText = task.MessageType.ToLower() switch
                    {
                        "image" => "📷 Фото",
                        "video" => "📹 Видео",
                        "voice" => "🎤 Голосовое сообщение",
                        "file" => "📎 Файл",
                        _ => task.MessageText
                    };

                    // 3. Формируем заголовки
                    string senderName = _userCache.GetDisplayName(task.SenderId);
                    string pushTitle = senderName;
                    string pushBody = bodyText;

                    if (cachedChat.Type != ConversationType.direct)
                    {
                        pushTitle = cachedChat.Name;
                        pushBody = $"{senderName}: {bodyText}";
                    }

                    // Фильтрация получателей конкретного сообщения
                    var finalRecipientIds = new List<Guid>();
                    foreach (var recipientId in potentialRecipients)
                    {
                        // Не шлем автору этого конкретного сообщения
                        if (recipientId == task.SenderId) continue;

                        bool isOnline = _userCache.IsOnline(recipientId);
                        if (isOnline)
                        {
                            // 2. Если онлайн, узнаем, какой чат у него сейчас открыт на экране
                            Guid? activeChatId = _userCache.GetCurrentChatId(recipientId);

                            // УСЛОВИЕ ФРОНТА: Приложение на переднем плане и открыт ИМЕННО ЭТОТ чат -> пуш НЕ шлем
                            if (activeChatId == conversationId)
                            {
                                continue; // Сообщение прилетит живьем по вебсокету
                            }
                        }

                        bool isMuted = memberSettings.TryGetValue(recipientId, out var settings) && settings.IsMuted;
                        bool isMentioned = task.TargetUserIds.Contains(recipientId); // В TargetUserIds мы передали validMentionIds

                        if (isMuted && !isMentioned)
                            continue;

                        finalRecipientIds.Add(recipientId);
                    }

                    if (!finalRecipientIds.Any()) continue;

                    // 5. Выгрузка токенов устройств для прошедших фильтр
                    var devices = await db.DeviceTokens
                        .Where(d => finalRecipientIds.Contains(d.UserId))
                        .ToListAsync(ct);

                    if (!devices.Any()) continue;

                    // 6. Формируем контракты данных Firebase
                    foreach (var device in devices)
                    {
                        int userUnreadCount = memberSettings.TryGetValue(device.UserId, out var s) ? s.UnreadCount : 0;

                        var fcmMessage = new Message()
                        {
                            Token = device.Token,
                            Notification = new Notification()
                            {
                                Title = pushTitle,
                                Body = pushBody
                            },
                            Data = new Dictionary<string, string>()
                                {
                                    { "chatId", conversationId.ToString() },
                                    { "messageId", task.MessageId.ToString() },
                                    { "type", "message" },
                                    { "unreadCount", userUnreadCount.ToString() }
                                },
                            Android = new AndroidConfig()
                            {
                                Priority = Priority.High
                            }
                        };

                        // Добавляем сообщение в общий пул на отправку и связываем с девайсом для потенциального удаления
                        fcmMessagesToSend.Add(fcmMessage);
                    }
                }
            }

            // Отправляем все сформированные сообщения
            if (fcmMessagesToSend.Count > 0)
            {
                var messagingInstance = FirebaseMessaging.DefaultInstance;

                // Для сохранения логики чистки токенов на лету при массовой отправке,
                // мы используем SendAllAsync. Он возвращает BatchResponse, где порядок результатов совпадает с порядком сообщений.
                foreach (var chunk in fcmMessagesToSend.Chunk(500))
                {
                    BatchResponse batchResponse = await messagingInstance.SendEachAsync(chunk, ct);
                    bool needsDbSave = false;
                    var deadTokenStrings = new List<string>();

                    for (int i = 0; i < batchResponse.Responses.Count; i++)
                    {
                        var response = batchResponse.Responses[i];
                        if (!response.IsSuccess && response.Exception != null)
                        {
                            var ex = response.Exception;
                            var failedMessage = chunk[i];
                            if (ex.MessagingErrorCode == MessagingErrorCode.Unregistered || ex.MessagingErrorCode == MessagingErrorCode.InvalidArgument)
                            {
                                _logger.LogWarning("Токен устройства устарел: {Token}. Пометка на удаление...", failedMessage.Token);

                                deadTokenStrings.Add(failedMessage.Token);
                                //// Ищем токен в бд по значению строки, чтобы удалить
                                //var deadTokenObj = await db.DeviceTokens.FirstOrDefaultAsync(d => d.Token == failedMessage.Token, ct);
                                //if (deadTokenObj != null)
                                //{
                                //    db.DeviceTokens.Remove(deadTokenObj);
                                //    needsDbSave = true;
                                //}
                            }
                            else
                            {
                                _logger.LogError(ex, "Ошибка отправки пуша на токен {Token}", failedMessage.Token);
                            }
                        }
                    }

                    if (deadTokenStrings.Any())
                    {
                        var tokensToRemove = await db.DeviceTokens.Where(d => deadTokenStrings.Contains(d.Token)).ToListAsync(ct);
                        if (tokensToRemove.Any())
                        {
                            db.DeviceTokens.RemoveRange(tokensToRemove);
                            await db.SaveChangesAsync(ct);
                        }
                    }

                    //// Сохраняем пачкой все удаления "мёртвых" токенов, если они были зафиксированы
                    //if (needsDbSave)
                    //{
                    //    await db.SaveChangesAsync(ct);
                    //}
                }
            }
        }
    }

    public class BatchProcessor2 : IBatchProcessor<Task2>
    {
        private readonly ILogger<BatchProcessor2> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly UserCache _userCache;
        private readonly IHubContext<ChatHub> _hubContext;

        public BatchProcessor2(ILogger<BatchProcessor2> logger, IServiceProvider serviceProvider, UserCache userCache, IHubContext<ChatHub> hubContext)
        {
            try
            {
                _logger = logger;
                _serviceProvider = serviceProvider;
                _userCache = userCache;
                _hubContext = hubContext;

                logger.LogInformation("BatchProcessor2 constructor");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BatchProcessor2 constructor failed");
                throw;
            }
        }

        public async Task ProcessBatchAsync(List<Task2> _batch, CancellationToken ct)
        {
            if (_batch.Count == 0) return;

            var currentBatch = _batch.ToList();
            _batch.Clear();
            _logger.LogDebug($"my-debug ProcessBatchAsync batch size: {currentBatch.Count}");
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();

                await ProcessSignalRMentionsAsync(currentBatch, db, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки пакета упоминаний");
            }
        }

        private async Task ProcessSignalRMentionsAsync(List<Task2> batchToSend, ChatDbContext db, CancellationToken ct)
        {
            // Собираем из батча все задачи, где были реальные упоминания пользователей
            var mentionTasks = batchToSend
                .Where(t => t.TargetUserIds != null && t.TargetUserIds.Any())
                .ToList();
            _logger.LogDebug($"my-debug mentionTasks: {mentionTasks.Count}");
            if (mentionTasks.Any())
            {
                // Группируем по парам ChatId + UserId, чтобы не делать дублирующие запросы
                var uniqueUserConversations = mentionTasks
                    .SelectMany(t => t.TargetUserIds.Select(userId => new { t.ConversationId, UserId = userId }))
                    .Distinct()
                    .GroupBy(uc => uc.ConversationId);

                foreach (var conversationGroup in uniqueUserConversations)
                {
                    var conversationId = conversationGroup.Key;
                    var userIdsInChat = conversationGroup.Select(g => g.UserId).ToList();

                    // За один запрос пачкой собираем UnreadCount и списки непрочитанных ID меншенов
                    var membersData = await db.ConversationMembers
                        .Where(cm => cm.ConversationId == conversationId && userIdsInChat.Contains(cm.UserId))
                        .Select(cm => new
                        {
                            cm.UserId,
                            cm.UnreadCount,
                            cm.LastReadMessageId,
                            UnreadMentionIds = db.Messages
                                .Where(m => m.ConversationId == conversationId
                                         && !m.IsDeleted
                                         && (cm.LastReadMessageId == null || m.Id > cm.LastReadMessageId)
                                         && m.Mentions.Any(mention => mention.UserId == cm.UserId))
                                .OrderBy(m => m.Id)
                                .Select(m => m.Id.ToString())
                        .ToList()
                        })
                    .ToListAsync(ct);

                    _logger.LogDebug($"my-debug membersData: {membersData.Count}");
                    // Рассылаем SignalR ивенты персонально каждому упомянутому сотруднику
                    foreach (var memberInfo in membersData)
                    {
                        var connectionId = _userCache.GetConnectionId(memberInfo.UserId);

                        if (!string.IsNullOrEmpty(connectionId))
                        {

                            //// 1. unread_count_updated (без упоминаний)
                            //_ = _hubContext.Clients.Client(connectionId).SendAsync("unread_count_updated", new
                            //{
                            //    conversation_id = conversationId,
                            //    unread_count = memberInfo.UnreadCount,
                            //    last_read_message_id = memberInfo.LastReadMessageId?.ToString()
                            //}, ct);

                            // 2. отправляем только список ID упоминаний
                            var mentionsPayload = new UnreadMentionsUpdatedPayload
                            {
                                conversation_id = conversationId,
                                unread_mention_ids = memberInfo.UnreadMentionIds
                            };
                            _ = _hubContext.Clients.Client(connectionId).SendAsync("unread_mentions_updated", mentionsPayload, ct);
                            _logger.LogDebug($"my-debug unread_mentions_updated sent to conversation {conversationId} for user {memberInfo.UserId.ToString()} unread_mention_ids: {string.Join(',', mentionsPayload.unread_mention_ids)}");
                        }
                    }
                }
            }
        }
    }

    public class BatchProcessor3 : IBatchProcessor<Task3>
    {
        private readonly ILogger<BatchProcessor3> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly UserCache _userCache;
        private readonly IHubContext<ChatHub> _hubContext;

        public BatchProcessor3(ILogger<BatchProcessor3> logger, IServiceProvider serviceProvider, UserCache userCache, IHubContext<ChatHub> hubContext)
        {
            try
            {
                _logger = logger;
                _serviceProvider = serviceProvider;
                _userCache = userCache;
                _hubContext = hubContext;

                logger.LogInformation("BatchProcessor3 constructor");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "BatchProcessor3 constructor failed");
                throw;
            }
        }

        public async Task ProcessBatchAsync(List<Task3> _batch, CancellationToken ct)
        {
            if (_batch.Count == 0) return;

            var currentBatch = _batch.ToList();
            _batch.Clear();
            _logger.LogDebug($"my-debug ProcessBatchAsync batch size: {currentBatch.Count}");
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
                var idmClient = scope.ServiceProvider.GetRequiredService<IIdmApiClient>();
                var urlResolver = scope.ServiceProvider.GetRequiredService<IChatPathUrlResolver>();

                await ProcessBotCommandsAsync(currentBatch, db, idmClient, urlResolver, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки пакета bot-команд");
            }
        }

        /// <summary>
        /// Детерминированный синтетический внешний id беседы для автомаппинга.
        /// Диапазон больших отрицательных чисел не пересекается с реальными Telegram-идами.
        /// </summary>
        private static string BuildAutoExternalChatId(Guid conversationId)
        {
            var bytes = conversationId.ToByteArray();
            // & long.MaxValue вместо Math.Abs: не бросает OverflowException при long.MinValue.
            long raw = BitConverter.ToInt64(bytes, 0) & long.MaxValue;
            return "-" + (9000000000000000L + raw % 900000000000000L).ToString();
        }

        /// <summary>
        /// Обработка bot-команд (пользователь ввёл "/..." или нажал кнопку инлайн-клавиатуры):
        /// 1. Пересылаем событие в ИДМ (POST /api/chatbot/command).
        /// 2. Скрываем клавиатуру у сообщения: сбрасываем KeyboardJson в БД и шлём message_updated с keyboard=null.
        /// </summary>
        private async Task ProcessBotCommandsAsync(List<Task3> batchToSend, ChatDbContext db, IIdmApiClient idmClient, IChatPathUrlResolver urlResolver, CancellationToken ct)
        {
            _logger.LogDebug($"my-debug bot command batch: {batchToSend.Count}");

            foreach (var task in batchToSend)
            {
                try
                {
                    _logger.LogDebug("my-debug bot-command task: type={MessageType} messageId={MessageId} conv={ConversationId} sender={SenderId} text={Text}",
                        task.MessageType, task.MessageId, task.ConversationId, task.SenderId, task.MessageText);

                    // 1. Внешний ID чата для ИДМ
                    var externalChatId = await db.ExternalChatMappings
                        .Where(m => m.ConversationId == task.ConversationId)
                        .Select(m => m.ExternalChatId)
                        .FirstOrDefaultAsync(ct);

                    if (string.IsNullOrEmpty(externalChatId))
                    {
                        // Автомаппинг: у беседы нет внешнего id — создаём детерминированный синтетический,
                        // чтобы команды доходили до ИДМ с реальным chat_id, а ответы ИДМ могли вернуться
                        // в эту же беседу (SendExternalMessage ищет маппинг по ExternalChatId).
                        externalChatId = BuildAutoExternalChatId(task.ConversationId);
                        try
                        {
                            db.ExternalChatMappings.Add(new ExternalChatMapping
                            {
                                ExternalChatId = externalChatId,
                                ConversationId = task.ConversationId
                            });
                            await db.SaveChangesAsync(ct);
                            _logger.LogDebug("my-debug bot-command: создан автомаппинг {ExternalChatId} для беседы {ConversationId}",
                                externalChatId, task.ConversationId);
                        }
                        catch (Exception mappingEx)
                        {
                            // Гонка: параллельная команда в той же беседе уже создала маппинг — берём его.
                            _logger.LogWarning(mappingEx, "my-debug bot-command: не удалось создать автомаппинг для беседы {ConversationId}, пробуем прочитать существующий", task.ConversationId);
                            try
                            {
                                externalChatId = await db.ExternalChatMappings
                                    .Where(m => m.ConversationId == task.ConversationId)
                                    .Select(m => m.ExternalChatId)
                                    .FirstOrDefaultAsync(ct);
                            }
                            catch (Exception reReadEx)
                            {
                                // БД недоступна и на перечитывании — не роняем весь батч.
                                _logger.LogError(reReadEx, "my-debug bot-command: не удалось прочитать автомаппинг для беседы {ConversationId}", task.ConversationId);
                                continue;
                            }
                            if (string.IsNullOrEmpty(externalChatId))
                            {
                                _logger.LogError("my-debug bot-command: маппинг для беседы {ConversationId} отсутствует — команда не будет доставлена в ИДМ", task.ConversationId);
                                continue;
                            }
                        }
                    }

                    // 2. IDM ID отправителя команды
                    var senderIdmId = await db.Users
                        .Where(u => u.Id == task.SenderId)
                        .Select(u => u.IdmUserId)
                        .FirstOrDefaultAsync(ct);

                    _logger.LogDebug("my-debug bot-command resolved: externalChatId={ExternalChatId} senderIdmId={SenderIdmId}",
                        externalChatId, senderIdmId);

                    // 3. Нажатие кнопки (PressButton): Task3.MessageId - это сообщение с клавиатурой.
                    //    Сообщение при нажатии НЕ создаётся - это системное событие, а не сообщение.
                    //    Обычные команды "/..." (набранные вручную) - обычные сообщения, клавиатуру не трогают.
                    long? keyboardMessageId = null;
                    int? keyboardExternalIdmId = null;
                    string? keyboardJson = null;
                    string? commandForIdm = task.MessageText;
                    string? pressedEmoji = null;

                    if (task.MessageType == "bot_button_click")
                    {
                        var kbData = await db.Messages
                            .Where(m => m.Id == task.MessageId && m.ConversationId == task.ConversationId && !m.IsDeleted && m.KeyboardJson != null)
                            .Select(m => new { m.ExternalIdmId, m.KeyboardJson })
                            .FirstOrDefaultAsync(ct);

                        if (kbData != null)
                        {
                            keyboardMessageId = task.MessageId;
                            keyboardExternalIdmId = kbData.ExternalIdmId;
                            keyboardJson = kbData.KeyboardJson;

                            // Клиент мог прислать команду ("/accept_yes") или эмодзи кнопки ("👍") - приводим к каноничному виду
                            var resolved = ResolvePressedButton(keyboardJson, task.MessageText);
                            pressedEmoji = resolved.Emoji;
                            commandForIdm = resolved.Command ?? task.MessageText;
                        }
                        else
                            _logger.LogDebug("my-debug bot-button-click: ВНИМАНИЕ сообщение с клавиатурой не найдено для messageId={MessageId} conv={ConversationId}",
                                task.MessageId, task.ConversationId);

                        _logger.LogDebug("my-debug bot-button-click resolved: keyboardExternalIdmId={KeyboardExternalIdmId} commandForIdm={Command} emoji={Emoji}",
                            keyboardExternalIdmId, commandForIdm, pressedEmoji);
                    }

                    // Защита: сообщение без внешнего id ИДМ (ExternalIdmId == null, пришло от ИДМ с id <= 0)
                    // ИДМ не сможет найти заявку — не дёргаем ИДМ и не меняем локальное состояние, кнопки остаются.
                    if (task.MessageType == "bot_button_click" && !keyboardExternalIdmId.HasValue)
                    {
                        _logger.LogWarning("my-debug bot-button-click: у сообщения {MessageId} нет внешнего id ИДМ (ExternalIdmId=null) — заявка не будет обработана. Кнопки остаются.", task.MessageId);
                        continue;
                    }

                    // 4. Отправляем событие в ИДМ (для ЛЮБОЙ команды - и нажатия кнопки, и набранной вручную)
                    var dto = new BotCommandRequestDto
                    {
                        chat_id = externalChatId,
                        user_idm_id = senderIdmId,
                        command = commandForIdm,
                        message_text = task.MessageText,
                        message_id = task.MessageId,
                        keyboard_message_id = keyboardMessageId,
                        keyboard_external_message_id = keyboardExternalIdmId
                    };
                    _logger.LogDebug("my-debug bot-command sending to IDM: {@Dto}", dto);

                    var sendResult = await idmClient.SendBotCommandAsync(dto, ct);
                    _logger.LogDebug("my-debug bot-command send result from IDM: {Result} for messageId={MessageId}",
                        sendResult, task.MessageId);

                    // КРИТЕРИЙ УСПЕХА (договорённость с ИДМ): HTTP 2xx означает, что заявка подтверждена
                    // или отклонена в ИДМ. Ошибки доставки в Telegram гасятся на стороне ИДМ и на статус не влияют.
                    // При неуспехе локальное состояние чата НЕ меняем: кнопки остаются, реакция не ставится.
                    if (!sendResult)
                    {
                        _logger.LogWarning("my-debug bot-command: ИДМ не обработала команду (заявка не подтверждена/отклонена). messageId={MessageId} conv={ConversationId} — кнопки остаются",
                            task.MessageId, task.ConversationId);
                        continue;
                    }

                    // 5. Только для нажатия кнопки и только после успешной обработки в ИДМ:
                    //    реакция + скрытие клавиатуры + ОДНО событие message_edited с keyboard: null и реакциями
                    if (keyboardMessageId.HasValue)
                    {
                        // 5.1 Реакция-«след» нажатия — ставим ПЕРВОЙ, чтобы попасть в массив реакций события
                        if (!string.IsNullOrWhiteSpace(pressedEmoji))
                        {
                            bool alreadyReacted = await db.MessageReactions
                                .AnyAsync(r => r.MessageId == keyboardMessageId.Value
                                            && r.UserId == task.SenderId
                                            && r.Emoji == pressedEmoji, ct);

                            if (!alreadyReacted)
                            {
                                db.MessageReactions.Add(new MessageReaction
                                {
                                    MessageId = keyboardMessageId.Value,
                                    UserId = task.SenderId,
                                    Emoji = pressedEmoji
                                });
                                await db.SaveChangesAsync(ct);
                            }
                        }

                        // 5.2 Скрываем клавиатуру в БД
                        await db.Messages
                            .Where(m => m.Id == keyboardMessageId.Value)
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(m => m.KeyboardJson, (string?)null)
                                .SetProperty(m => m.UpdatedAt, DateTime.UtcNow), ct);

                        // 5.3 Актуальные реакции сообщения (включая только что поставленную)
                        var kbReactions = await db.MessageReactions
                            .Where(r => r.MessageId == keyboardMessageId.Value)
                            .GroupBy(r => r.Emoji)
                            .Select(g => new ReactionGroupDto
                            {
                                emoji = g.Key,
                                count = g.Count(),
                                userIds = g.Select(r => r.UserId).ToList(),
                                isMine = false // групповая рассылка — персональный isMine фронт вычислит сам
                            })
                            .ToListAsync(ct);

                        // Собираем ПОЛНЫЙ объект сообщения, чтобы фронт просто перерисовал его без клавиатуры
                        var kbMessage = await db.Messages
                            .Where(m => m.Id == keyboardMessageId.Value)
                            .Select(m => new
                            {
                                m.SenderId,
                                m.Type,
                                m.Text,
                                m.CreatedAt,
                                m.UpdatedAt,
                                m.IsDeleted,
                                m.ReplyToMessageId
                            })
                            .FirstOrDefaultAsync(ct);

                        if (kbMessage != null)
                        {
                            var kbAttachments = await db.FileAttachments
                                .Where(a => a.MessageId == keyboardMessageId.Value)
                                .Select(a => new AttachmentDto
                                {
                                    id = a.Id,
                                    file_name = a.FileName,
                                    file_size = a.FileSize,
                                    mime_type = a.MimeType,
                                    url = urlResolver.ResolveUrl(a.StoragePath),
                                    thumbnail_url = urlResolver.ResolveUrl(a.ThumbnailPath),
                                    duration = a.Duration,
                                    type = a.Type
                                })
                                .ToListAsync(ct);

                            var kbMentions = await db.MessageMentions
                                .Where(mm => mm.MessageId == keyboardMessageId.Value)
                                .Select(mm => new UserMention(mm.UserId, mm.DisplayName))
                                .ToListAsync(ct);

                            var senderUser = _userCache.GetUser(kbMessage.SenderId);

                            // Одно событие по договорённости: keyboard: null + актуальный массив реакций
                            await _hubContext.Clients.Group(task.ConversationId.ToString()).SendAsync("message_edited", new MessageDto
                            {
                                id = keyboardMessageId.Value,
                                conversation_id = task.ConversationId,
                                sender_id = kbMessage.SenderId,
                                sender = new UserBriefDto
                                {
                                    id = kbMessage.SenderId,
                                    display_name = senderUser?.DisplayName ?? "-",
                                    avatar_url = urlResolver.ResolveUrl(senderUser?.AvatarUrl),
                                    avatar_thumb_url = urlResolver.ResolveAvatarThumbUrl(senderUser?.AvatarUrl)
                                },
                                type = kbMessage.Type.ToString().ToLower(),
                                text = kbMessage.Text,
                                is_edited = true,
                                updated_at = kbMessage.UpdatedAt,
                                created_at = kbMessage.CreatedAt,
                                is_deleted = kbMessage.IsDeleted,
                                reply_to_id = kbMessage.ReplyToMessageId,
                                attachments = kbAttachments,
                                mentions = kbMentions,
                                keyboard = null, // кнопки скрыты
                                reactions = kbReactions
                            }, ct);
                        }

                        _logger.LogDebug("my-debug keyboard hidden for message {MessageId} in conversation {ConversationId}",
                            keyboardMessageId.Value, task.ConversationId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка обработки bot-команды {MessageId} в чате {ConversationId}",
                        task.MessageId, task.ConversationId);
                }
            }
        }

        /// <summary>
        /// По KeyboardJson сообщения и значению, присланному клиентом при нажатии, находит нажатую кнопку.
        /// pressedValue может быть текстом команды ("/accept_yes") или эмодзи кнопки ("👍").
        /// Возвращает эмодзи кнопки (для реакции) и текст команды (для ИДМ).
        /// </summary>
        private static (string? Emoji, string? Command) ResolvePressedButton(string? keyboardJson, string pressedValue)
        {
            if (string.IsNullOrWhiteSpace(keyboardJson) || string.IsNullOrWhiteSpace(pressedValue)) return (null, null);

            try
            {
                var keyboard = JsonSerializer.Deserialize<KeyboardData>(keyboardJson);
                if (keyboard?.Rows == null) return (null, null);

                foreach (var row in keyboard.Rows)
                    foreach (var button in row)
                    {
                        bool matchesCommand = string.Equals(button.Action, $"command:{pressedValue}", StringComparison.OrdinalIgnoreCase);
                        bool matchesEmoji = string.Equals(button.Text, pressedValue, StringComparison.Ordinal);

                        if (matchesCommand || matchesEmoji)
                        {
                            const string prefix = "command:";
                            string? command = button.Action != null && button.Action.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                                ? button.Action.Substring(prefix.Length)
                                : null;
                            return (button.Text, command);
                        }
                    }
            }
            catch (JsonException)
            {
                // битый JSON - реакцию не ставим
            }

            return (null, null);
        }
    }
}
