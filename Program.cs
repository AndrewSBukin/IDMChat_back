
using Asp.Versioning;
using FFMpegCore.Enums;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using IDMChat.Domain;
using IDMChat.DTO;
using IDMChat.Hubs;
using IDMChat.Middleware;
//using IDMChat.Middleware;
using IDMChat.Models;
using IDMChat.Services;
using IDMChat.Utils;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using NLog;
using NLog.Web;
using Swashbuckle.AspNetCore.SwaggerGen;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;

namespace IDMChat
{
    public class Program
    {
        //public static string AppBaseUrl { get; set; } = "";
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddDbContextPool<ChatDbContext>(options =>
            {
                var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
                options.UseSqlServer(connectionString, sqlOptions =>
                {
                    sqlOptions.CommandTimeout(30);
                    sqlOptions.MaxBatchSize(100);
                    sqlOptions.EnableRetryOnFailure(3);
                });
                options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
                options.EnableSensitiveDataLogging(false);
                options.EnableDetailedErrors(false);
            }, poolSize: 256);

            builder.Services.AddHttpClient();
            builder.Services.AddHttpClient<IIdmApiClient, IdmApiClient>(client =>
            {
                // Мастер-URL ИДМ из настроек; при некорректном/пустом значении — фолбэк на прод, чтобы приложение не падало на старте.
                client.BaseAddress = Uri.TryCreate(builder.Configuration["Idm:BaseUrl"], UriKind.Absolute, out var idmUri)
                    ? idmUri
                    : new Uri("https://idmbb.ru:8085");
                client.DefaultRequestHeaders.Add("X-Internal-Api-Key", "SuperSecretKey_IdmToChat_2026_SecureToken!");
                client.DefaultRequestHeaders.Add("Accept", "application/json");
            });
            builder.Services.AddControllers();
            builder.Services.AddMemoryCache();
            builder.Services.AddSingleton<ChatStateCache>();
            builder.Services.AddSingleton<UserCache>();
            builder.Services.AddSingleton<LoginRateLimiter>();
            builder.Services.AddHostedService<CacheWarmupService>();
            builder.Services.AddSignalR(options =>
            {
                options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
            });
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = "API v1", Version = "v1" });
                //options.SwaggerDoc("v2", new OpenApiInfo { Title = "API v2", Version = "v2" });

                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    In = ParameterLocation.Header,
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "Bearer"
                });

                options.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    {
                        new OpenApiSecurityScheme
                        {
                            Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                        },
                        Array.Empty<string>()
                    }
                });

                options.DocInclusionPredicate((version, desc) =>
                {
                    var versionAttr = desc.CustomAttributes()
                        .OfType<ApiVersionAttribute>()
                        .FirstOrDefault();

                    if (versionAttr == null) return true; // Методы без версии показывать

                    return versionAttr.Versions.Any(v => $"v{v.MajorVersion}" == version);
                });

                options.OperationFilter<AddVersionParameterFilter>();
            });

            builder.Services.AddCors(options =>
            {
                options.AddPolicy("AllowClient",
                    policy => policy.WithOrigins(
                        "http://localhost:3000",
                        "http://localhost:55975",
                        "https://idmbb.ru:8091",
                        "https://idmbb.ru:8092",
                        "http://idmbb.ru:8090")
                                    .AllowAnyMethod()
                                    .AllowAnyHeader()
                                    .AllowCredentials());
            });

            builder.Services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.AssumeDefaultVersionWhenUnspecified = true;
                options.ReportApiVersions = true;  // Возвращать версии в заголовках
                options.ApiVersionReader = new UrlSegmentApiVersionReader(); // Версия в URL
            })
            .AddMvc();


            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = builder.Configuration["Jwt:Issuer"],
                        ValidAudience = builder.Configuration["Jwt:Audience"],
                        RequireExpirationTime = true,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]))
                    };

                    // Для SignalR - получение токена из query string
                    options.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];
                            var path = context.HttpContext.Request.Path;
                            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/chatHub"))
                            {
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        }
                    };
                });

            builder.Services.AddAuthorization();

            //builder.Services.AddSingleton<IBackgroundBatchQueue, BackgroundBatchQueue>();
            //builder.Services.AddHostedService<BatchProcessor1>(); // background writer
            builder.Services.AddScoped<IBatchProcessor<Task1>, BatchProcessor1>();
            builder.Services.AddScoped<IBatchProcessor<Task2>, BatchProcessor2>();
            builder.Services.AddScoped<IBatchProcessor<Task3>, BatchProcessor3>();

            // Регистрируем две инфраструктурные очереди (как делали ранее)
            builder.Services.AddSingleton<IBackgroundBatchQueue<Task1>, BackgroundBatchQueue<Task1>>();
            builder.Services.AddSingleton<IBackgroundBatchQueue<Task2>, BackgroundBatchQueue<Task2>>();
            builder.Services.AddSingleton<IBackgroundBatchQueue<Task3>, BackgroundBatchQueue<Task3>>();

            // Регистрируем ДВА фоновых воркера. Фреймворк сам запустит ExecuteAsync для каждого!
            builder.Services.AddHostedService<BatchProcessor<Task1>>();
            builder.Services.AddHostedService<BatchProcessor<Task2>>();
            builder.Services.AddHostedService<BatchProcessor<Task3>>();

            // Маппер DTO сообщений (зависит от ChatDbContext и IChatPathUrlResolver — поэтому Scoped)
            builder.Services.AddScoped<IMessageDtoMapper, MessageDtoMapper>();

            builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
            {
                options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            });
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<IChatPathUrlResolver, ChatPathUrlResolver>();
            builder.Services.AddScoped<INewMessageService, NewMessageService>();
            builder.Services.AddScoped<IAuthContextService, AuthContextService>();
            builder.Services.AddScoped<IClubSyncService, ClubSyncService>();

            //builder.Services.Configure<ExceptionHandlerOptions>(options =>
            //{
            //    options.AllowStatusCode404Response = true; // Разрешаем нашему хендлеру отдавать 404 статус
            //});

            builder.Logging.AddConsole();
            builder.Logging.AddDebug(); // <-- ВАЖНО для вывода в VS
            builder.Logging.AddEventSourceLogger();
            builder.Host.UseNLog();

            // Firebase
            var env = builder.Environment;
            var firebaseKeyPath = Path.Combine(Directory.GetCurrentDirectory(), "idm-messenger-firebase-adminsdk-fbsvc-6af49cdc4a.json");

            if (File.Exists(firebaseKeyPath))
            {
                using var stream = new FileStream(firebaseKeyPath, FileMode.Open, FileAccess.Read);
                FirebaseApp.Create(new AppOptions()
                {
                    Credential = GoogleCredential.FromStream(stream)
                });
            }
            else
            {
                // Логгер или предупреждение, чтобы локально у вас не падало без этого файла
                Console.WriteLine("Критическая ошибка: Файл ключа Firebase не найден!");
            }
            //builder.Services.AddScoped<IPushNotificationService, PushNotificationService>();

            var app = builder.Build();

            app.Use(async (context, next) =>
            {
                try
                {
                    // Пропускаем запрос дальше по конвейеру к контроллерам
                    await next();
                }
                catch (Exception exception)
                {
                    // Сюда прилетят абсолютно ВСЕ необработанные ошибки вашего приложения
                    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
                    logger.LogError(exception, "Unhandled exception captured by Custom Middleware");

                    context.Response.ContentType = "application/json";

                    // Полностью сохраняем вашу логику свитч-кейсов и статус-кодов!
                    if (exception is RateLimitException rateLimitEx)
                    {
                        context.Response.StatusCode = 429;
                        context.Response.Headers.RetryAfter = rateLimitEx.RetryAfterSeconds.ToString();

                        await context.Response.WriteAsJsonAsync(new
                        {
                            code = "RATE_LIMIT",
                            message = rateLimitEx.Message,
                            retryAfter = rateLimitEx.RetryAfterSeconds
                        });
                    }
                    else if (exception is UnauthorizedAccessException)
                    {
                        var ex = exception as UnauthorizedAccessException;
                        context.Response.StatusCode = 403;
                        await context.Response.WriteAsJsonAsync(ex.Message);
                    }
                    else
                    {
                        var (statusCode, code, message) = exception switch
                        {
                            NotFoundException => (404, "NOT_FOUND", exception.Message),
                            ForbiddenException => (403, "FORBIDDEN", exception.Message),
                            ValidationException => (400, "VALIDATION_ERROR", exception.Message),
                            UnauthorizedException => (401, "UNAUTHORIZED", "Требуется авторизация"),
                            _ => (500, "INTERNAL_ERROR", "Internal error")
                        };

                        // Неизвестные ошибки: клиенту отдаём generic-сообщение,
                        // а полную информацию (включая стектрейс) пишем в отдельный debug-канал
                        if (statusCode == 500)
                        {
                            NLog.LogManager.GetLogger("ExceptionDebug")
                                .Error(exception,
                                    "Unhandled exception. TraceId={TraceId}, Method={Method}, Path={Path}",
                                    context.TraceIdentifier,
                                    context.Request.Method,
                                    context.Request.Path);
                        }

                        context.Response.StatusCode = statusCode;
                        await context.Response.WriteAsJsonAsync(new { code, message });
                    }
                }
            });

            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI(options =>
                {
                    options.SwaggerEndpoint("/swagger/v1/swagger.json", "v1");
                    //options.SwaggerEndpoint("/swagger/v2/swagger.json", "v2");
                });
            }

            app.UseMiddleware<LoggingMiddleware>();

            app.UseHttpsRedirection();
            app.UseCors("AllowClient");

            app.UseAuthentication();
            app.UseMiddleware<ActiveUserMiddleware>();
            app.UseAuthorization();

            app.Use(async (context, next) =>
            {
                // Проверяем, авторизован ли пользователь в данный момент по JWT
                if (context.User.Identity?.IsAuthenticated == true)
                {
                    // Извлекаем Guid пользователя из Claims токена (через ваше расширение или явным образом)
                    var userIdClaim = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

                    if (Guid.TryParse(userIdClaim, out var userId))
                    {
                        var userCache = context.RequestServices.GetRequiredService<UserCache>();

                        // Быстро вытаскиваем профиль из оперативной памяти сервера
                        var cachedUser = userCache.GetUser(userId);

                        // Если флаг блокировки взведен — шлем жесткий от ворот поворот (403)
                        if (cachedUser != null && !cachedUser.IsActive)
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            context.Response.ContentType = "application/json";
                            await context.Response.WriteAsJsonAsync(new { code = "ACCOUNT_BLOCKED", message = "Ваш аккаунт заблокирован. Доступ к чату запрещен." });
                            return; // Прерываем конвейер
                        }
                    }
                }

                // Если всё хорошо или запрос публичный — идем дальше
                await next();
            });

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new PhysicalFileProvider(Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")),
                RequestPath = "",
                OnPrepareResponse = ctx =>
                {
                    ctx.Context.Response.Headers.Append("Cache-Control", "public,max-age=86400");
                    ctx.Context.Response.Headers.Append("Expires", DateTime.UtcNow.AddDays(1).ToString("R"));
                }
            });


            app.MapControllers();
            app.MapHub<ChatHub>("/chatHub");

            var logger = app.Services.GetRequiredService<ILogger<Program>>();
            app.Lifetime.ApplicationStopping.Register(() =>
            {
                logger.LogWarning("Server stopping, waiting for active requests...");
                Thread.Sleep(5000); // Дать время завершить сохранения
                logger.LogWarning("Server stopped");
            });

            app.Run();
        }
    }

    public class AddVersionParameterFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var version = context.ApiDescription
                .CustomAttributes()
                .OfType<ApiVersionAttribute>()
                .FirstOrDefault()?
                .Versions
                .FirstOrDefault();
            if (version == null) return;

            operation.Parameters ??= new List<OpenApiParameter>();

            var versionParam = operation.Parameters.FirstOrDefault(p => p.Name == "version" && p.In == ParameterLocation.Path);
            if (versionParam != null)
            {
                versionParam.Example = new Microsoft.OpenApi.Any.OpenApiString(version.MajorVersion?.ToString() ?? "1");
                versionParam.Schema.Default = new OpenApiString(version.MajorVersion?.ToString() ?? "1");
            }
        }
    }
}
