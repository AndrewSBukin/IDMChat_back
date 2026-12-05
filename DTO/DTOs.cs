using IDMChat.Controllers;
using IDMChat.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace IDMChat.DTO
{

    public record ErrorDto
    {
        public string code { get; internal set; }
        public string message { get; internal set; }
    }

    #region Auth
    public class RefreshRequest
    {
        public string refresh_token { get; set; } = string.Empty;
    }

    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class LoginResultDto
    {
        public string access_token { get; set; }
        public string refresh_token { get; set; }
        public int expires_in { get; set; }
        public UserDto user { get; set; }
        public List<string> permissions { get; set; } = new List<string>();
        public Dictionary<string, int> limits { get; set; } = new Dictionary<string, int>();
        public List<ClubDto> clubs { get; set; } = new List<ClubDto>();
        public List<MenuDto> menu { get; set; } = new List<MenuDto>();
        public int? staffId { get; set; }
    }
    public class ClubDto
    {
        public int id { get; set; }
        public string bbID { get; set; } = string.Empty;
        public string name { get; set; } = string.Empty;
        public CityDto city { get; set; } = new CityDto();
        public bool isPartner { get; internal set; }
    }
    public class CityDto
    {
        public int gmt { get; set; }
        public string name { get; set; } = string.Empty;

    }
    public class RefreshResultDto
    {
        public string access_token { get; set; } = string.Empty;
        //public string refresh_token { get; set; } = string.Empty;
        public int expires_in { get; set; }
    }
    public class MenuDto
    {
        public string key { get; set; } = string.Empty;
        public string scope { get; set; } = string.Empty;
        public string title { get; set; } = string.Empty;
        public string icon { get; set; } = string.Empty;
        public int order { get; set; }
        public List<MenuDto> children { get; set; } = new List<MenuDto>();

    }
    #endregion


    public record PinDto
    {
        public bool is_pinned { get; internal set; }
    }
    public record MuteDto
    {
        public bool is_muted { get; internal set; }
    }
    public record AddMemberResult
    {
        public int added { get; internal set; }
        public List<Guid> member_ids { get; internal set; }
    }

    public record MessagesDto
    {
        public List<MessageDto> messages { get; internal set; }
        public bool has_more { get; internal set; }
    }
    public record MessageReadByDto
    {
        public long message_id { get; internal set; }
        public int read_count { get; internal set; }
        public List<UserBriefDto> read_by { get; internal set; }
    }

    /// <summary>
    /// Why not full message?
    /// </summary>
    public record EditMessageResult
    {
        public long id { get; internal set; }
        public string text { get; internal set; }
        public DateTime? updated_at { get; internal set; }
        public List<UserMention> mentions { get; set; } = new();
    }

    public record UnreadCountDto(int unread_count);

    public record UnreadCountErrorDto(int unread_count, string error);

    #region Medialinks in conversations
    public record MediaDto
    {
        public List<MediaInfoResponse> items { get; set; }
        public int total { get; set; }
    }
    public record FilesDto
    {
        public List<FileInfoResponse> items { get; set; }
        public int total { get; set; }
    }
    public record VoiceMessagesDto
    {
        public List<VoiceMessageResponse> items { get; set; }
        public int total { get; set; }
    }
    public record LinksDto
    {
        public List<LinkResponse> items { get; set; }
        public int total { get; set; }
    }

    public record UploadAvatarResult
    {
        public string? avatar_url { get; internal set; }
    }

    public class CommonItemResponce
    {
        public long message_id { get; set; }
        public Guid sender_id { get; set; }
        public string sender_name { get; set; } = string.Empty;
        public DateTime created_at { get; set; }
        public string url { get; set; } = string.Empty;

    }
    public class MediaInfoResponse: CommonItemResponce
    {
        public Guid id { get; set; }
        public string type { get; set; } = string.Empty; // "image" или "video"
        public int? duration { get; set; }
        public string? thumbnail_url { get; set; }
    }

    public class FileInfoResponse: CommonItemResponce
    {
        public Guid id { get; set; }
        public string file_name { get; set; } = string.Empty;
        public long file_size { get; set; }
        public string mime_type { get; set; } = string.Empty;
    }

    public class VoiceMessageResponse: CommonItemResponce
    {
        public Guid id { get; set; }
        public int duration { get; set; }  // длительность в секундах
    }

    public class LinkResponse: CommonItemResponce
    {
        //public string? title { get; set; }  // можно позже добавить, вытаскивая <title> из HTML
        //public string? description { get; set; }
        //public string? image_url { get; set; }
    }
    #endregion


    // Firebase (Соблюдаем snake_case фронтенда)
    public record RegisterTokenRequest(string token, string platform, string deviceId);
    public record DeleteTokenRequest(string deviceId);


    public class MarkAsReadRequest
    {
        public long? last_read_message_id { get; set; }
    }

    public class PinRequest
    {
        [Required]
        public bool is_pinned { get; set; }
    }

    // Request DTO (можно поместить внутри контроллера или вынести в отдельный файл)
    public class UpdateConversationRequest
    {
        [MaxLength(100)]
        public string? name { get; set; }

        [MaxLength(500)]
        public string? avatar_url { get; set; }
    }

    public class MuteRequest
    {
        [Required]
        public bool is_muted { get; set; }
    }

    public class AddMembersRequest
    {
        [Required]
        [MinLength(1)]
        public List<Guid> MemberIds { get; set; } = new();
    }

    // Request DTO
    public class CreateConversationRequest
    {
        /// <summary>
        /// [Direct, Group]
        /// </summary>
        [Required]
        public string Type { get; set; }

        [Required]
        public List<Guid> MemberIds { get; set; } = new();

        [MaxLength(100)]
        public string? Name { get; set; }

        [MaxLength(500)]
        public string? AvatarUrl { get; set; }
    }

    public class EditMessageRequest
    {
        [Required]
        public string text { get; set; } = string.Empty;
        public List<UserMention> mentions { get; set; } = new();
    }

    public class DeleteMessagesRequest
    {
        [Required]
        [MinLength(1)]
        public List<long> message_ids { get; set; } = new();
    }

    public class DeleteMessagesResult
    {
        public List<long> deleted_ids { get; set; } = new();
        public List<long> skipped_ids { get; set; } = new();
    }

    // Response DTOs
    public class ConversationsResponse
    {
        public List<ConversationResponse> conversations { get; set; } = new();
        public int total { get; set; }
    }

    public class ConversationResponse
    {
        public Guid id { get; set; }
        public string type { get; set; }
        public string? name { get; set; }
        public string? avatar_url { get; set; }
        public string? avatar_thumb_url { get; set; }
        public List<MemberResponse> members { get; set; } = new();
        public LastMessageDto? last_message { get; set; }
        public DateTime updated_at { get; set; }

        // user-specific:
        public bool is_pinned { get; set; }
        public bool is_muted { get; set; }
        public int unread_count { get; set; }
        public long? last_read_message_id { get; set; }
        public List<string> unread_mention_ids { get; set; } = new();
    }

    public class UnreadCountUpdatedPayload
    {
        public Guid conversation_id { get; set; }
        public int unread_count { get; set; }
        public long? last_read_message_id { get; set; }
        //public List<string> unread_mention_ids { get; set; } = new();
    }

    public class MemberResponse
    {
        public string? custom_status { get; set; }

        public Guid id { get; set; }
        public string display_name { get; set; } = string.Empty;
        public string? avatar_url { get; set; }
        public string? avatar_thumb_url { get; set; }
        public string? role { get; set; }
        public string? status { get; set; }
        public bool is_online { get; set; }
        public DateTime? last_seen_at { get; set; }
        public DateTime joined_at { get; set; }
    }

    public class LastMessageDto
    {
        public LastMessageDto() { }
        public LastMessageDto(Conversation conversation)
        {
            id = conversation.LastMessage!.Id;
            text = conversation.LastMessage.Text.Length > 100
                ? conversation.LastMessage.Text.Substring(0, 100) + "..."
                : conversation.LastMessage.Text;
            type = conversation.LastMessage.Type.ToString().ToLower();
            sender_id = conversation.LastMessage.SenderId;
            created_at = conversation.LastMessage.CreatedAt;
        }
        public long id { get; set; }
        public string text { get; set; } = string.Empty;
        public string type { get; set; } = string.Empty;
        public Guid sender_id { get; set; }
        public string sender_name { get; internal set; } = string.Empty;
        public DateTime created_at { get; set; }
        public List<AttachmentDto> attachments { get; internal set; } = new();
        public List<UserMention> mentions { get; internal set; } = new();
        public List<ReactionGroupDto> reactions { get; internal set; } = new();
    }

    public readonly record struct UserMention(Guid user_id, string display_name);

    public class MessageDto
    {
        public long id { get; set; }
        public Guid conversation_id { get; set; }

        public Guid sender_id { get; set; }
        public UserBriefDto sender { get; set; } = null!;

        public string type { get; set; } = string.Empty;
        public string? text { get; set; }
        public string? keyboard_json { get; set; }
        public List<AttachmentDto>? attachments { get; set; }

        // Инлайн-клавиатура сообщения (кнопки). null - клавиатуры нет
        public KeyboardDto? keyboard { get; set; }

        public ReplyPreviewDto? reply_to { get; set; }
        public long? reply_to_id { get; set; }

        public bool is_edited { get; set; }
        public bool is_deleted { get; set; }
        public DateTime created_at { get; set; }
        public DateTime? updated_at { get; set; }

        public int read_count { get; set; }

        public bool is_forwarded { get; set; }
        public UserBriefDto? forward_from { get; set; }

        // ⚠️ Для личных чатов, для групп от 5 человек - null
        public List<UserBriefDto>? read_by { get; set; }

        public List<UserMention> mentions { get; set; } = new List<UserMention>();

        public List<ReactionGroupDto> reactions { get; set; } = new();

        public bool is_pinned { get; set; }
        public Guid? pinned_by { get; set; }
        public DateTime? pinned_at { get; set; }
    }

    public record PinMessageRequestDto(long messageId);

    public class AttachmentDto
    {
        public Guid id { get; set; }
        public string file_name { get; set; } = string.Empty;
        public long file_size { get; set; }
        public string mime_type { get; set; } = string.Empty;
        public string url { get; set; } = string.Empty;
        public string? thumbnail_url { get; set; }
        public int? duration { get; set; }
        public FilesController.FileType type { get; set; }
        public List<double>? waveform { get; set; }
    }
    public class ConversationUpdatedDto
    {
        public Guid id { get; internal set; }
        public string type { get; internal set; }
        public string? name { get; internal set; }
        public string? avatar_url { get; internal set; }
        public DateTime? updated_at { get; internal set; }
        public LastMessageDto? last_message { get; internal set; }
        public string? avatar_thumb_url { get; set; }
        public int unread_count { get; internal set; }
        public List<string> unread_mention_ids { get; internal set; }
        public List<MemberResponse> participants { get; internal set; }
    }
    public class ReplyPreviewDto
    {
        public long id { get; set; }
        public Guid sender_id { get; set; }
        public string sender_name { get; set; } = string.Empty;
        public string text { get; set; } = string.Empty;
        public string type { get; set; } = string.Empty; // text, image, etc.
        public List<AttachmentDto> attachments { get; set; } = new List<AttachmentDto>();
    }

    public class UserBriefDto
    {
        public Guid id { get; set; }
        public string display_name { get; set; } = string.Empty;
        public string? avatar_url { get; set; }
        public string? avatar_thumb_url { get; set; }
    }

    public class UploadFileResponse
    {
        public Guid Id { get; set; }
        public string FileName { get; set; } = string.Empty;
        public long FileSize { get; set; }
        public string MimeType { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string? ThumbnailUrl { get; set; }
        public int? Duration { get; set; }
        public List<double>? waveform { get; set; }
    }
    public class UploadMultipleFilesResponse
    {
        public List<UploadFileResponse> files { get; set; } = new();
    }

    public record ForwardMessagesDto(
        List<long> MessageIds,       // Что пересылаем (оригинальные Message.Id)
        Guid TargetConversationId    // Куда пересылаем
    );

    public record HubForwardMessagesDto(
        Guid target_conversation_id,
        List<long> message_ids,
        List<string> temp_ids
    );

    public class ReactionGroupDto
    {
        public string emoji { get; set; } = string.Empty;
        public int count { get; set; }
        public List<Guid> userIds { get; set; } = new();
        public bool isMine { get; set; }
    }
    public record ReactionAddedResponseDto(
        string emoji,
        Guid userId,
        int count
    );
    public record AddReactionRequestDto(string emoji);

    public class KeyboardDto
    {
        public string type { get; set; } = "inline";
        public List<List<ButtonDto>> rows { get; set; } = new();
        public bool is_persistent { get; set; }
    }

    public class ButtonDto
    {
        public string text { get; set; } = string.Empty;
        public string? command { get; set; }   // текст команды, которую клиент отправит при нажатии (напр. "/accept_yes")
        public string? url { get; set; }
    }


    public class ChangeRoleRequestDto
    {
        public string role { get; set; }
    }

    #region Folders
    public class ChatFolderDto
    {
        public Guid id { get; set; }
        public string title { get; set; } = string.Empty;
        public int position { get; set; }
        public List<Guid> conversation_ids { get; set; } = new(); // Обычные чаты папки
        public List<Guid> pinned_conversation_ids { get; set; } = new(); // Закрепленные чаты папки
        public DateTime created_at { get; set; }
        public DateTime updated_at { get; set; }
    }

    public class ChatFoldersListResponseDto
    {
        public List<ChatFolderDto> folders { get; set; } = new();
        public List<Guid> all_folder_pinned_ids { get; set; } = new();
    }

    public class CreateChatFolderRequestDto
    {
        public string title { get; set; } = string.Empty;

        // Массив чатов опционален, инициализируем пустым списком
        public List<Guid>? conversation_ids { get; set; } = new();
    }

    public class RenameChatFolderRequestDto
    {
        public string title { get; set; } = string.Empty;
    }

    public class ReorderChatFoldersRequestDto
    {
        public List<Guid> folder_ids { get; set; } = new();
    }

    public class AddChatsToFolderRequestDto
    {
        public List<Guid> conversation_ids { get; set; } = new();
    }

    public class PinChatsInFolderRequestDto
    {
        public List<Guid> conversation_ids { get; set; } = new();
    }
    #endregion

    #region Settings
    // Request DTO
    public class UpdateSettingsRequest
    {
        public bool? notifications_enabled { get; set; }
        public bool? sound_enabled { get; set; }

        [MaxLength(10)]
        public string? language { get; set; }

        [RegularExpression("^(system|light|dark)$", ErrorMessage = "Theme must be 'system', 'light', or 'dark'")]
        public string? theme { get; set; }
    }

    // Response DTO
    public class UserSettingsResponse
    {
        public bool notifications_enabled { get; set; }
        public bool sound_enabled { get; set; }
        public string language { get; set; } = "ru";
        public string theme { get; set; } = "system";
    }
    #endregion

    #region Profile

    public record ProfileDto
    {
        public Guid id { get; internal set; }
        public string username { get; internal set; }
        public string display_name { get; internal set; }
        public string? avatar_url { get; internal set; }
        public string phone { get; internal set; }
        public string email { get; internal set; }
        public string status { get; internal set; }
        public string? custom_status { get; internal set; }
        public bool is_online { get; internal set; }
        public DateTime last_seen_at { get; internal set; }
    }

    public record AvatarDto
    {
        public string? avatar_url { get; internal set; }
    }

    public class UpdateProfileRequest
    {
        public string? display_name { get; set; }
        public string? phone { get; set; }
        public string? email { get; set; }
        public UserPresenceStatus? status { get; set; }
        public string? custom_status { get; set; }
    }
    #endregion

    #region User
    public class UserDto
    {
        public Guid id { get; set; }
        public string username { get; set; } = string.Empty;
        public string display_name { get; set; } = string.Empty;
        public string? avatar_url { get; set; }
        public string? status { get; set; }
        public string? custom_status { get; set; }
        public bool is_online { get; set; }
        public DateTime last_seen_at { get; set; }
        public string? role { get; set; }
        public DefaultSectionDto? defaultSection { get; set; }
        public string? clubLandingKey { get; set; }
    }
    public class DefaultSectionDto
    {
        public string? key { get; set; }
        public string? scope { get; set; }

    }
    public record UsersDto
    {
        public int total { get; internal set; }
        public List<UserDto> users { get; internal set; }
    }

    #endregion

    #region IDM integration
    public class IdmVerifyRequestDto
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    // Пакет с данными, которые ИДМ вернет чату при успешной проверке
    public class IdmAuthResultDto
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;       // Роль пользователя в ИДМ ("Admin" / "User")
        public string CompanyCode { get; set; } = string.Empty; // Тот самый `idm` код компании
    }

    public class ExternalMessageRequestDto
    {
        public string chat_id { get; set; } = string.Empty; // Например, "-100123456"
        public string text { get; set; } = string.Empty;    // Текст уведомления
        public int id { get; set; }                         // внешний уникальный ключ сообщения
        public int? reply_to_id { get; set; }               // внешний уникальный ключ сообщения, на которое отвечаем этим сообщением
        public string code { get; set; }                    // пустой для текстовых сообщений и "media" для фото/видео, которые надо преобразовать. В text лежит список локальных путей к файлам.
        public string? keyboard { get; set; }               // тип инлайн-клавиатуры, напр. "accept" (👍/👎). null - без клавиатуры
    }

    /// <summary>
    /// Контракт события bot-команды для ИДМ: POST /api/chatbot/command
    /// </summary>
    public class BotCommandRequestDto
    {
        public string? chat_id { get; set; }                // Внешний ID чата из ExternalChatMappings (напр. "-100123456")

        public int? user_idm_id { get; set; }                // IDM ID отправителя команды

        public string? command { get; set; }               // Текст команды (напр. "/accept_yes")

        public string? message_text { get; set; }           // Полный текст сообщения-команды

        public long message_id { get; set; }                // Внутренний ID сообщения-команды в чате

        public long? keyboard_message_id { get; set; }       // Внутренний ID сообщения, у которого скрывается клавиатура

        public int? keyboard_external_message_id { get; set; } // Внешний ID (ИДМ) сообщения с клавиатурой - по нему ИДМ опознаёт своё сообщение
    }
    #endregion

    public class SearchMessagesResponseDto
    {
        public List<FoundMessageItemDto> results { get; set; } = new();
        public bool hasMore { get; set; }
        public int totalCount { get; set; }
    }

    public class FoundMessageItemDto
    {
        public long id { get; set; } // long ID сообщения для перехода в истории
        public Guid conversationId { get; set; }
        public Guid senderId { get; set; }
        //public string sender_name { get; set; } = string.Empty;
        //public string? sender_avatar_url { get; set; }
        public string content { get; set; } = string.Empty;
        public string type { get; set; } = "text";
        public DateTime createdAt { get; set; }
        public HighlightDto highlight { get; set; }
        // Новые необязательные поля (аддитивно): сниппет обрезан? полная длина исходного текста?
        public bool contentTruncated { get; set; }
        public int fullLength { get; set; }
    }

    public class HighlightDto
    {
        public int start { get; set; }
        public int length { get; set; }

    }

    public class UnreadMentionsUpdatedPayload
    {
        public Guid conversation_id { get; set; }
        public List<string> unread_mention_ids { get; set; } = new();
    }

    #region Menu & Access
    public enum AccessEffect
    {
        Grant = 1, // Явно разрешено (имеет приоритет над дефолтом роли)
        Deny = 2   // Явно запрещено (блокирует доступ, даже если роль разрешает)
    }

    public class AuthContextResponse
    {
        public AuthUserDto user { get; set; } = null!;

        public List<string> permissions { get; set; } = new();

        public Dictionary<string, int> limits { get; set; } = new();

        public List<ThinClubDto> clubs { get; set; } = new();

        public List<MenuItemDto> menu { get; set; } = new();
    }

    public class AuthUserDto
    {
        public string id { get; set; } = string.Empty;

        public string fullName { get; set; } = string.Empty;

        public string role { get; set; } = string.Empty; // "manager", "cashier" для подписи в UI

        public SectionPointerDto? defaultSection { get; set; }

        public string? clubLandingKey { get; set; }
    }

    public class SectionPointerDto
    {
        public string key { get; set; } = string.Empty;

        public string scope { get; set; } = string.Empty; // "app" или "club"
    }

    public class ThinClubDto
    {
        public int id { get; set; }

        public string bbid { get; set; } = string.Empty;

        public string name { get; set; } = string.Empty;

        public string idm { get; set; } = string.Empty;

        public CityDto city { get; set; } = null!;
    }


    public class MenuItemDto
    {
        public string key { get; set; } = string.Empty;

        public string scope { get; set; } = string.Empty; // "app" или "club"

        public string title { get; set; } = string.Empty;

        public string icon { get; set; } = string.Empty; // Семантический ключ иконки ("chat", "home")

        public int order { get; set; }

        public List<MenuItemChildDto> children { get; set; } = new();
    }


    public class MenuItemChildDto
    {
        public string key { get; set; } = string.Empty;

        public string title { get; set; } = string.Empty;

        public string icon { get; set; } = string.Empty;

        public int order { get; set; }
    }
    #endregion

    public record IdmClubDto(
        int Id,
        string Code,      // Маппится в Code (bbID)
        string Idm,       // IDM
        string Name,      // Название клуба
        string CityName,  // Денормализованный город ("Ростов-на-Дону")
        int CityGmt       // Таймзона города (напр. 3)
    );

    #region Desctop updates
    public class DesktopUpdateResponse
    {
        public string? version { get; set; }
        public int build { get; set; }
        public string? url { get; set; }
        public string? sha256 { get; set; }
    }
    #endregion
}
