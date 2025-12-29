using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using System.Linq;

namespace AIBridgePlugin
{
    /// <summary>
    /// G-Core WebAPI와 통신하여 VCA 알람 등을 전송하는 클라이언트
    /// </summary>
    public class GCoreApiClient : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;
        private readonly string _username;
        private readonly string _password;
        private readonly ILogger<GCoreApiClient>? _logger;
        private string? _authToken;
        private DateTime _tokenExpiry = DateTime.MinValue;
        private readonly string _logPrefix;

        public GCoreApiClient(string baseUrl, string username, string password, string? parentPluginIp = null, ILogger<GCoreApiClient>? logger = null)
        {
            _baseUrl = baseUrl.TrimEnd('/');
            _username = username;
            _password = password;
            _logger = logger;
            
            // G-Core 주소 검증 및 로깅
            DebugLogger.Log($"🔧 GCoreApiClient created with baseUrl: {_baseUrl}");
            
            // SSL 인증서 검증 완전 비활성화 (개발/테스트 환경용)
            var handler = new HttpClientHandler()
            {
                ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                UseDefaultCredentials = false,
                SslProtocols = System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls11 | System.Security.Authentication.SslProtocols.Tls
            };
            
            // SSL 검증 우회를 위한 서비스 포인트 매니저 설정
            System.Net.ServicePointManager.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => true;
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls11 | System.Net.SecurityProtocolType.Tls;
            
            _httpClient = new HttpClient(handler);
            _httpClient.Timeout = TimeSpan.FromSeconds(60); // 타임아웃을 60초로 증가
        }

        /// <summary>
        /// G-Core API에 인증하여 토큰을 획득합니다
        /// </summary>
        private async Task<bool> AuthenticateAsync()
        {
            try
            {
                if (!string.IsNullOrEmpty(_authToken) && DateTime.Now < _tokenExpiry)
                {
                    // DebugLogger.Log($"🔑 Using existing valid token (expires: {_tokenExpiry:yyyy-MM-dd HH:mm:ss})");
                    return true; // 기존 토큰이 유효함
                }

                // 재시도 로직 (최대 3회)
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    try
                    {
                        if (await TryAuthenticateAsync(attempt))
                        {
                            return true;
                        }
                    }
                    catch (TaskCanceledException) when (attempt < 3)
                    {
                        DebugLogger.Log($"⚠️ Authentication attempt {attempt} timed out, retrying...");
                        await Task.Delay(2000 * attempt); // 점진적 지연
                        continue;
                    }
                }

                DebugLogger.Log($"❌ All authentication attempts failed");
                return false;
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"❌ Authentication exception: {ex.Message}");
                DebugLogger.Log($"❌ Exception details: {ex}");
                _logger?.LogError(ex, "Error during G-Core API authentication");
                return false;
            }
        }

        private async Task<bool> TryAuthenticateAsync(int attempt)
        {
            try
            {
                // DebugLogger.Log($"🔑 Starting G-Core authentication (attempt {attempt}): {_baseUrl}/api/1/Login");
                // DebugLogger.Log($"🔑 Username: {_username}");

                var loginRequest = new
                {
                    username = _username,
                    password = _password
                };

                var json = JsonSerializer.Serialize(loginRequest);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync($"{_baseUrl}/api/1/Login", content);
                
                // DebugLogger.Log($"🔑 Authentication response: {response.StatusCode}");
                
                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    // DebugLogger.Log($"🔑 Authentication response body: {responseContent}");
                    
                    var loginResponse = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    
                    if (loginResponse.TryGetProperty("accessToken", out var accessTokenElement))
                    {
                        _authToken = accessTokenElement.GetString();
                        _tokenExpiry = DateTime.Now.AddHours(1); // 토큰 유효 시간 추정
                        
                        _httpClient.DefaultRequestHeaders.Authorization = 
                            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authToken);
                        
                        // DebugLogger.Log($"✅ G-Core authentication successful, token expires: {_tokenExpiry:yyyy-MM-dd HH:mm:ss}");
                        _logger?.LogInformation("G-Core API authentication successful");
                        return true;
                    }
                    else
                    {
                        DebugLogger.Log($"❌ No accessToken found in authentication response");
                        DebugLogger.Log($"❌ Available properties: {string.Join(", ", loginResponse.EnumerateObject().Select(p => p.Name))}");
                    }
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    DebugLogger.Log($"❌ Authentication failed: {response.StatusCode}, Error: {errorContent}");
                }

                _logger?.LogError("G-Core API authentication failed: {StatusCode}", response.StatusCode);
                return false;
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"❌ Authentication exception: {ex.Message}");
                DebugLogger.Log($"❌ Exception details: {ex}");
                _logger?.LogError(ex, "Error during G-Core API authentication");
                return false;
            }
        }

        /// <summary>
        /// VCA 알람을 G-Core에 전송합니다 (AIBridge 이벤트 데이터 직접 사용)
        /// </summary>
        /// <param name="channelIndex">AIBridge 채널 인덱스</param>
        /// <param name="detections">AI 탐지 결과</param>
        /// <param name="timestamp">이벤트 발생 시간</param>
        /// <param name="eventTypeId">G-Core 이벤트 타입 ID (기본값: 4)</param>
        /// <param name="cameraName">카메라 이름</param>
        public async Task<bool> SendVcaAlarmAsync(int channelIndex, List<Detection> detections, DateTime? timestamp = null, int eventTypeId = 4, string cameraName = "")
        {
            try
            {
                try
                {
                    // DebugLogger.Log($"🚀 Starting VCA alarm send: AIBridge Channel {channelIndex}, Camera: {cameraName}, EventType {eventTypeId}, Detections: {detections.Count}");
                }
                catch (IOException) { }

                if (!await AuthenticateAsync())
                {
                    try
                    {
                        DebugLogger.Log($"❌ Authentication failed, cannot send VCA alarm");
                    }
                    catch (IOException) { }
                    return false;
                }

                // 인증 헤더 재확인 및 설정
                if (string.IsNullOrEmpty(_authToken))
                {
                    try
                    {
                        DebugLogger.Log($"❌ Auth token is null or empty after authentication");
                    }
                    catch (IOException) { }
                    return false;
                }

                // HttpClient 헤더 재설정
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Authorization = 
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authToken);
                _httpClient.DefaultRequestHeaders.Accept.Clear();
                _httpClient.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

                try
                {
                    // File.AppendAllText(debugFile, $"🔧 HttpClient headers reset: Auth={_authToken?.Substring(0, Math.Min(10, _authToken?.Length ?? 0))}..., Accept=application/json\n");
                }
                catch (IOException) { }

                var eventTime = timestamp ?? DateTime.UtcNow;
                
                // VCAlarmQueueNotification 스키마에 맞게 데이터 구성
                var vcaAlarmNotification = new
                {
                    viewer = new
                    {
                        channelID = channelIndex, // AIBridge 채널 인덱스 사용
                        channelName = string.IsNullOrEmpty(cameraName) ? $"AI Channel {channelIndex}" : cameraName,
                        globalNo = channelIndex
                    },
                    notification = "NewAlarm", // PlcViewerAlarmState enum 값
                    alarmID = (long)(DateTime.UtcNow.Ticks / 10000), // 고유 알람 ID
                    typeID = new 
                    { 
                        eventTypeID = eventTypeId, 
                        eventName = "AI_PERSON_DETECTED" 
                    },
                    clientHost = "AIBridgePlugin",
                    clientType = "SDKClient", // PlcClientType enum의 유효한 값
                    clientAccount = "system"
                };

                var json = JsonSerializer.Serialize(vcaAlarmNotification);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                try
                {
                    // File.AppendAllText(debugFile, $"📤 Sending VCAlarmQueueNotification to: {_baseUrl}/api/1/Media/PLC/Actions/ViewerNotification/VCAlarmQueueNotification\n");
                    // File.AppendAllText(debugFile, $"📤 VCAlarmQueueNotification JSON: {json}\n");
                }
                catch (IOException) { }

                // G-Core API 스펙에 따라 VCAlarmQueueNotification 엔드포인트 사용
                var response = await _httpClient.PostAsync($"{_baseUrl}/api/1/Media/PLC/Actions/ViewerNotification/VCAlarmQueueNotification", content);

                try
                {
                    // DebugLogger.Log($"📡 VCA alarm response: {response.StatusCode}");
                }
                catch (IOException) { }

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        // DebugLogger.Log($"✅ VCA alarm sent successfully: AIBridge Channel {channelIndex}, Response: {responseContent}");
                    }
                    catch (IOException) { }
                    _logger?.LogInformation("VCA alarm sent successfully for AIBridge channel {ChannelIndex} using EventDataSet schema", channelIndex);
                    return true;
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        DebugLogger.Log($"❌ VCA alarm failed: {response.StatusCode}, Error: {errorContent}");
                    }
                    catch (IOException) { }
                    _logger?.LogError("Failed to send VCA alarm: {StatusCode}, {Content}", response.StatusCode, errorContent);
                    return false;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    DebugLogger.Log($"❌ VCA alarm exception: {ex.Message}");
                    DebugLogger.Log($"❌ Exception details: {ex}");
                }
                catch (IOException) { }
                _logger?.LogError(ex, "Error sending VCA alarm for AIBridge channel {ChannelIndex}", channelIndex);
                return false;
            }
        }

        /// <summary>
        /// 활성 이벤트 목록을 조회하여 실제 존재하는 eventTypeId를 찾습니다.
        /// </summary>
        public async Task<int?> GetAvailableEventTypeIdAsync()
        {
            try
            {
                if (!await AuthenticateAsync())
                {
                    DebugLogger.Log($"❌ Authentication failed, cannot get active events");
                    return null;
                }

                // HttpClient 헤더 재설정
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Authorization = 
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authToken);
                _httpClient.DefaultRequestHeaders.Accept.Clear();
                _httpClient.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

                var response = await _httpClient.GetAsync($"{_baseUrl}/api/1/Media/PLC/Events?PageSizeLimit=100&PageIndex=0");
                
                try
                {
                    // DebugLogger.Log($"📡 Active events response: {response.StatusCode}");
                }
                catch (IOException) { }

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        // DebugLogger.Log($"📋 Active events response: {responseContent}");
                    }
                    catch (IOException) { }

                    // JSON 파싱하여 eventTypeId 추출
                    try
                    {
                        var jsonDoc = JsonDocument.Parse(responseContent);
                        if (jsonDoc.RootElement.TryGetProperty("pageItems", out var pageItems) && pageItems.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var item in pageItems.EnumerateArray())
                            {
                                // eventHeader 안에 eventTypeID가 있음
                                if (item.TryGetProperty("eventHeader", out var eventHeader) && 
                                    eventHeader.TryGetProperty("eventTypeID", out var eventTypeIdElement))
                                {
                                    var eventTypeId = eventTypeIdElement.GetInt32();
                                    // DebugLogger.Log($"✅ Found available eventTypeId: {eventTypeId}");
                                    return eventTypeId;
                                }
                            }
                        }
                    }
                    catch (JsonException ex)
                    {
                        DebugLogger.Log($"❌ JSON parsing error: {ex.Message}");
                    }
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    DebugLogger.Log($"❌ Failed to get active events: {response.StatusCode}, Error: {errorContent}");
                }

                return null;
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"❌ Get active events exception: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 이벤트 시작을 G-Core로 전송합니다. (G-View 이벤트 목록에 표시됨)
        /// </summary>
        /// <param name="channelIndex">AIBridge 채널 인덱스</param>
        /// <param name="detections">AI 탐지 결과</param>
        /// <param name="timestamp">이벤트 발생 시간</param>
        /// <param name="eventTypeId">G-Core 이벤트 타입 ID (기본값: 4)</param>
        /// <param name="cameraName">카메라 이름</param>
        public async Task<bool> SendEventStartAsync(int channelIndex, List<Detection> detections, DateTime? timestamp = null, int eventTypeId = 4, string cameraName = "",
            string userMessage = "", string deviceName = "", string channelName = "", string tmapEventName = "")
        {
            try
            {
                try
                {
                    // DebugLogger.Log($"🚀 Starting event start: AIBridge Channel {channelIndex}, Camera: {cameraName}, EventType {eventTypeId}, Detections: {detections.Count}");
                }
                catch (IOException) { }

                if (!await AuthenticateAsync())
                {
                    try
                    {
                        DebugLogger.Log($"❌ Authentication failed, cannot send event start");
                    }
                    catch (IOException) { }
                    return false;
                }

                // 인증 헤더 재확인 및 설정
                if (string.IsNullOrEmpty(_authToken))
                {
                    try
                    {
                        DebugLogger.Log($"❌ Auth token is null or empty after authentication");
                    }
                    catch (IOException) { }
                    return false;
                }

                // HttpClient 헤더 재설정
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Authorization = 
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _authToken);
                _httpClient.DefaultRequestHeaders.Accept.Clear();
                _httpClient.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

                try
                {
                    // File.AppendAllText(debugFile, $"🔧 HttpClient headers reset: Auth={_authToken?.Substring(0, Math.Min(10, _authToken?.Length ?? 0))}..., Accept=application/json\n");
                }
                catch (IOException) { }

                // 이벤트 시작 API에 맞게 데이터 구성 (완전한 스키마 사용)
                var eventTime = timestamp ?? DateTime.UtcNow;
                var eventId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); // 고유한 eventID 생성
                var eventDataId = eventId + channelIndex; // 고유한 eventDataID 생성
                
                var eventStartData = new
                {
                    eventDataID = eventDataId,
                    eventID = eventId,
                    eventTypeID = eventTypeId,
                    eventDataTime = eventTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    eventInt32_A = 0,
                    eventInt32_B = 0,
                    eventInt32_C = 0,
                    eventInt32_D = 0,
                    eventInt64_A = 0,
                    eventInt64_B = 0,
                    eventInt64_C = 0,
                    eventInt64_D = 0,
                    eventDouble_A = 0.0,
                    eventDouble_B = 0.0,
                    eventTime_A = eventTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    eventTime_B = eventTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    eventString_A = userMessage,
                    eventString_B = deviceName,
                    eventString_C = channelName,
                    eventString_D = tmapEventName,
                    eventData = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(detections))),
                    eventDataKind = 0L
                };

                try
                {
                    // File.AppendAllText(debugFile, $"📝 Event strings to be sent: A='{userMessage}', B='{deviceName}', C='{channelName}', D='{tmapEventName}'\n");
                }
                catch (IOException) { }

                var json = JsonSerializer.Serialize(eventStartData, new JsonSerializerOptions { WriteIndented = true });
                
                try
                {
                    // File.AppendAllText(debugFile, $"📤 Sending event start to: {_baseUrl}/api/1/Media/PLC/Events/{eventTypeId}\n");
                    // File.AppendAllText(debugFile, $"📤 Event start JSON: {json}\n");
                }
                catch (IOException) { }

                var content = new StringContent(json, Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync($"{_baseUrl}/api/1/Media/PLC/Events/{eventTypeId}", content);
                
                try
                {
                    // DebugLogger.Log($"📡 Event start response: {response.StatusCode}");
                }
                catch (IOException) { }

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        // DebugLogger.Log($"✅ Event start sent successfully: AIBridge Channel {channelIndex}, Response: {responseContent}");
                    }
                    catch (IOException) { }
                    return true;
                }
                else
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        DebugLogger.Log($"❌ Event start failed: {response.StatusCode}, Error: {errorContent}");
                    }
                    catch (IOException) { }
                    return false;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    DebugLogger.Log($"❌ Event start exception: {ex.Message}");
                    DebugLogger.Log($"❌ Exception details: {ex}");
                }
                catch (IOException) { }
                _logger?.LogError(ex, "Error sending event start for AIBridge channel {ChannelIndex}", channelIndex);
                return false;
            }
        }

        /// <summary>
        /// 사용자 정의 이벤트를 G-Core에 전송합니다
        /// </summary>
        /// <param name="channelId">미디어 채널 ID</param>
        /// <param name="eventType">이벤트 타입</param>
        /// <param name="eventData">이벤트 데이터</param>
        public async Task<bool> SendCustomEventAsync(int channelId, string eventType, object eventData)
        {
            try
            {
                if (!await AuthenticateAsync())
                {
                    return false;
                }

                var customEventRequest = new
                {
                    channelID = channelId,
                    eventType = eventType,
                    eventTime = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    data = eventData
                };

                var json = JsonSerializer.Serialize(customEventRequest);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync($"{_baseUrl}/api/1/Media/PLC/Actions?actionCode=CustomEvent", content);

                if (response.IsSuccessStatusCode)
                {
                    _logger?.LogInformation("Custom event sent successfully for channel {ChannelId}", channelId);
                    return true;
                }
                else
                {
                    _logger?.LogError("Failed to send custom event: {StatusCode}", response.StatusCode);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error sending custom event for channel {ChannelId}", channelId);
                return false;
            }
        }

        /// <param name="imageModuleId">G-Core 미디어 채널의 'source' 필드에 해당하는 ImageModuleId</param>

        public async Task<MediaChannel?> GetMediaChannelBySourceAsync(string imageModuleId)
        {
            try
            {
                try
                {
                    // DebugLogger.Log($"🔍 Looking up MediaChannel for ImageModuleId: {imageModuleId}");
                }
                catch (IOException) { }

                if (!await AuthenticateAsync())
                {
                    try
                    {
                        DebugLogger.Log($"❌ Authentication failed, cannot lookup MediaChannel");
                    }
                    catch (IOException) { }
                    return null;
                }

                // 필수 파라미터 포함하여 API 호출
                var requestUrl = $"{_baseUrl}/api/1/Resources/MediaChannels?PageSizeLimit=100&PageIndex=0";
                
                // G-Core API를 호출하여 모든 미디어 채널 목록을 가져옵니다.
                try
                {
                    // DebugLogger.Log($"🔍 Calling G-Core API: {requestUrl}");
                }
                catch (IOException) { }

                var response = await _httpClient.GetAsync(requestUrl);
                
                try
                {
                    // DebugLogger.Log($"📡 Media channels response: {response.StatusCode}");
                }
                catch (IOException) { }

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        DebugLogger.Log($"❌ Failed to get media channels: {response.StatusCode}, Error: {errorContent}");
                    }
                    catch (IOException) { }
                    _logger?.LogError("Failed to get media channels from G-Core: {StatusCode}", response.StatusCode);
                    return null;
                }

                var responseContent = await response.Content.ReadAsStringAsync();
                try
                {
                    // DebugLogger.Log($"📋 Media channels response body: {responseContent}");
                }
                catch (IOException) { }

                // G-Core API 응답 구조에 맞게 파싱 (pageItems 배열에서 추출)
                using var doc = JsonDocument.Parse(responseContent);
                var root = doc.RootElement;
                
                List<MediaChannel>? mediaChannels = null;
                
                if (root.TryGetProperty("pageItems", out var pageItems) && pageItems.ValueKind == JsonValueKind.Array)
                {
                    mediaChannels = new List<MediaChannel>();
                    
                    foreach (var item in pageItems.EnumerateArray())
                    {
                        var channel = new MediaChannel
                        {
                            NodeId = item.TryGetProperty("nodeId", out var nodeId) ? nodeId.GetString() ?? "" : "",
                            GlobalChannelNumber = item.TryGetProperty("globalChannelNumber", out var globalChannelNumber) ? globalChannelNumber.GetInt64() : 0,
                            MediaChannelId = item.TryGetProperty("mediaChannelID", out var mediaChannelId) ? mediaChannelId.GetInt64() : 0,
                            Name = item.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                            Description = item.TryGetProperty("description", out var description) ? description.GetString() : null,
                            IsTelecontrol = item.TryGetProperty("isTelecontrol", out var isTelecontrol) ? isTelecontrol.GetBoolean() : false,
                            Location = item.TryGetProperty("location", out var location) ? location.GetString() : null
                        };
                        
                        mediaChannels.Add(channel);
                    }
                    
                    try
                    {
                        // DebugLogger.Log($"✅ Parsed {mediaChannels.Count} media channels from pageItems");
                    }
                    catch (IOException) { }
                }
                else
                {
                    try
                    {
                        DebugLogger.Log($"❌ No pageItems found in response");
                    }
                    catch (IOException) { }
                }

                // 먼저 HardwareModules API를 호출하여 regNode와 매핑 확인
                try
                {
                    // DebugLogger.Log($"🔧 Starting HardwareModules API call for ImageModuleId: {imageModuleId}");
                }
                catch (IOException) { }
                var hardwareModules = await GetHardwareModulesAsync();
                try
                {
                    // DebugLogger.Log($"🔧 HardwareModules API completed. Found {hardwareModules?.Count ?? 0} hardware modules");
                }
                catch (IOException) { }
                
                // regNode가 imageModuleId와 일치하는 하드웨어 모듈 찾기
                var matchingHardwareModule = hardwareModules?.FirstOrDefault(h => h.RegNode.Equals(imageModuleId, StringComparison.OrdinalIgnoreCase));
                
                if (matchingHardwareModule != null)
                {
                    try
                    {
                        // DebugLogger.Log($"✅ Found matching hardware module: {matchingHardwareModule.Name} (regNode: {matchingHardwareModule.RegNode})");
                    }
                    catch (IOException) { }
                    
                    // 해당 하드웨어 모듈과 연결된 MediaChannel 찾기
                    // 여기서는 하드웨어 모듈 이름이나 다른 속성으로 매핑해야 할 수 있음
                    var targetChannel = mediaChannels?.FirstOrDefault(c => c.Name.Contains(matchingHardwareModule.Name) || c.NodeId.Equals(matchingHardwareModule.RegNode, StringComparison.OrdinalIgnoreCase));
                    
                    if (targetChannel != null)
                    {
                        try
                        {
                            // DebugLogger.Log($"✅ Found MediaChannel: {targetChannel.Name} (NodeId: {targetChannel.NodeId})");
                        }
                        catch (IOException) { }
                        return targetChannel;
                    }
                }
                
                // 기존 방식으로도 시도 (NodeId 직접 매칭)
                var fallbackChannel = mediaChannels?.FirstOrDefault(c => c.Source.Equals(imageModuleId, StringComparison.OrdinalIgnoreCase));
                
                if (fallbackChannel != null)
                {
                    try
                    {
                        // DebugLogger.Log($"✅ Found MediaChannel (fallback): ID {fallbackChannel.Id}, Source {fallbackChannel.Source}");
                    }
                    catch (IOException) { }
                    return fallbackChannel;
                }
                else
                {
                    try
                    {
                        DebugLogger.Log($"❌ No MediaChannel found for ImageModuleId: {imageModuleId}");
                        DebugLogger.Log($"📋 Available channels: {string.Join(", ", mediaChannels?.Select(c => $"ID:{c.Id},Source:{c.Source}") ?? new string[0])}");
                    }
                    catch (IOException) { }
                    return null;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    DebugLogger.Log($"❌ MediaChannel lookup exception: {ex.Message}");
                    DebugLogger.Log($"❌ Exception details: {ex}");
                }
                catch (IOException) { }
                _logger?.LogError(ex, "Error getting media channel for source {ImageModuleId}", imageModuleId);
                return null;
            }
        }

        /// <summary>
        /// G-Core에서 하드웨어 모듈 목록을 가져옵니다.
        /// </summary>
        public async Task<List<HardwareModule>?> GetHardwareModulesAsync()
        {
            try
            {
                try
                {
                    // DebugLogger.Log("🔧 GetHardwareModulesAsync: Starting authentication check");
                }
                catch (IOException) { }
                if (!await AuthenticateAsync())
                {
                    try
                    {
                        DebugLogger.Log("❌ Authentication failed for hardware modules request");
                    }
                    catch (IOException) { }
                    return null;
                }
                try
                {
                    // DebugLogger.Log("🔧 GetHardwareModulesAsync: Authentication successful, proceeding with API call");
                }
                catch (IOException) { }

                var requestUrl = $"{_baseUrl}/api/1/Resources/HardwareModules?PageSizeLimit=100&PageIndex=0";

                try
                {
                    // DebugLogger.Log($"🔧 Calling HardwareModules API: {requestUrl}");
                }
                catch (IOException) { }

                var response = await _httpClient.GetAsync(requestUrl);

                try
                {
                    // DebugLogger.Log($"🔧 Hardware modules response: {response.StatusCode}");
                }
                catch (IOException) { }

                if (!response.IsSuccessStatusCode)
                {
                    var errorContent = await response.Content.ReadAsStringAsync();
                    try
                    {
                        DebugLogger.Log($"❌ Failed to get hardware modules: {response.StatusCode}, Error: {errorContent}");
                    }
                    catch (IOException) { }
                    return null;
                }

                var responseContent = await response.Content.ReadAsStringAsync();
                try
                {
                    // DebugLogger.Log($"🔧 Hardware modules response body: {responseContent}");
                }
                catch (IOException) { }

                // HardwareModule 응답 구조 파싱
                using var doc = JsonDocument.Parse(responseContent);
                var root = doc.RootElement;

                List<HardwareModule>? hardwareModules = null;

                if (root.TryGetProperty("pageItems", out var pageItems) && pageItems.ValueKind == JsonValueKind.Array)
                {
                    hardwareModules = new List<HardwareModule>();

                    foreach (var item in pageItems.EnumerateArray())
                    {
                        var module = new HardwareModule
                        {
                            RegNode = item.TryGetProperty("regNode", out var regNode) ? regNode.GetString() ?? "" : "",
                            SerialNumber = item.TryGetProperty("serialNumber", out var serialNumber) ? serialNumber.GetString() : null,
                            Name = item.TryGetProperty("name", out var name) ? name.GetString() : null,
                            Type = item.TryGetProperty("type", out var type) ? type.GetString() : null,
                            SubType = item.TryGetProperty("subType", out var subType) ? subType.GetString() : null,
                            Active = item.TryGetProperty("active", out var active) ? active.GetBoolean() : false
                        };

                        hardwareModules.Add(module);
                    }

                    try
                    {
                        // DebugLogger.Log($"✅ Parsed {hardwareModules.Count} hardware modules from pageItems");
                    }
                    catch (IOException) { }
                }

                return hardwareModules;
            }
            catch (Exception ex)
            {
                try
                {
                    DebugLogger.Log($"❌ Exception getting hardware modules: {ex.Message}");
                }
                catch (IOException) { }
                _logger?.LogError(ex, "Error getting hardware modules from G-Core");
                return null;
            }
        }

        /// <summary>
        /// G-Core API에서 모든 이벤트 목록을 조회하여 이름과 ID 매핑 딕셔너리 반환
        /// </summary>
        /// <returns>이벤트 이름과 EventTypeId 매핑 딕셔너리</returns>
        public async Task<Dictionary<string, int>?> GetAllEventMappingsAsync()
        {
            var mappings = new Dictionary<string, int>();
            
            try
            {
                if (!await TryAuthenticateAsync(1))
                {
                    DebugLogger.Log($"❌ Authentication failed, cannot get event mappings");
                    return null;
                }

                var url = $"{_baseUrl}/api/1/Media/PLC/Events?PageSizeLimit=100&PageIndex=0";
                // DebugLogger.Log($"🔍 Fetching all event mappings from: {url}");

                var response = await _httpClient.GetAsync(url);
                
                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    // DebugLogger.Log($"📡 All events API response: {response.StatusCode}");
                    
                    // JSON 파싱하여 모든 이벤트의 이름과 ID 매핑 구축
                    using var document = JsonDocument.Parse(responseContent);
                    var root = document.RootElement;

                    if (root.TryGetProperty("pageItems", out var pageItems) && pageItems.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in pageItems.EnumerateArray())
                        {
                            if (item.TryGetProperty("eventHeader", out var eventHeader))
                            {
                                var eventTypeId = eventHeader.GetProperty("eventTypeID").GetInt32();
                                var eventNameFromApi = eventHeader.GetProperty("eventName").GetString();
                                
                                if (!string.IsNullOrEmpty(eventNameFromApi))
                                {
                                    // 여러 키로 매핑 (다양한 매칭 가능성 확보)
                                    mappings[eventNameFromApi.ToLowerInvariant()] = eventTypeId;
                                    
                                    // 공백을 언더스코어로 변환한 버전도 추가
                                    var underscoreVersion = eventNameFromApi.ToLowerInvariant().Replace(" ", "_");
                                    if (!mappings.ContainsKey(underscoreVersion))
                                    {
                                        mappings[underscoreVersion] = eventTypeId;
                                    }
                                    
                                    // DebugLogger.Log($"📋 Event mapping: '{eventNameFromApi}' → EventTypeId: {eventTypeId}");
                                }
                            }
                        }
                    }
                    
                    // DebugLogger.Log($"✅ Total event mappings created: {mappings.Count}");
                    
                    // 처음 몇 개 매핑만 로그 출력
                    var count = 0;
                    foreach (var mapping in mappings.Take(5))
                    {
                        // DebugLogger.Log($"  📋 Sample mapping {++count}: '{mapping.Key}' → {mapping.Value}");
                    }
                    if (mappings.Count > 5)
                    {
                        // DebugLogger.Log($"  ... and {mappings.Count - 5} more mappings");
                    }
                    
                    return mappings;
                }
                else
                {
                    DebugLogger.Log($"❌ All events API request failed: {response.StatusCode}");
                    return null;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"❌ Error in GetAllEventMappingsAsync: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// G-Core API에서 이벤트 목록을 조회하여 eventName과 매칭되는 eventTypeId 반환
        /// </summary>
        /// <param name="eventName">찾을 이벤트 이름 (예: "person_detected")</param>
        /// <returns>매칭되는 eventTypeId, 없으면 null</returns>
        public async Task<int?> GetEventTypeIdByNameAsync(string eventName)
        {
            
            try
            {
                if (!await TryAuthenticateAsync(1))
                {
                    DebugLogger.Log($"❌ Authentication failed, cannot get event type ID for: {eventName}");
                    return null;
                }

                var url = $"{_baseUrl}/api/1/Media/PLC/Events?PageSizeLimit=100&PageIndex=0";
                // DebugLogger.Log($"🔍 Searching for event type: '{eventName}' at {url}");

                var response = await _httpClient.GetAsync(url);
                
                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    // DebugLogger.Log($"📡 Events API response: {response.StatusCode}");
                    
                    // JSON 파싱하여 eventName과 일치하는 eventTypeId 찾기
                    using var document = JsonDocument.Parse(responseContent);
                    var root = document.RootElement;

                    if (root.TryGetProperty("pageItems", out var pageItems) && pageItems.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in pageItems.EnumerateArray())
                        {
                            if (item.TryGetProperty("eventHeader", out var eventHeader))
                            {
                                var eventTypeId = eventHeader.GetProperty("eventTypeID").GetInt32();
                                var eventNameFromApi = eventHeader.GetProperty("eventName").GetString();
                                
                                // DebugLogger.Log($"🔍 Found event: eventName='{eventNameFromApi}', eventTypeID={eventTypeId}");
                                
                                // eventName이 AI Bridge 이벤트 타입과 유사한지 확인
                                if (IsEventNameMatch(eventName, eventNameFromApi))
                                {
                                    // DebugLogger.Log($"✅ EVENT MATCH FOUND: '{eventName}' matches '{eventNameFromApi}' → eventTypeID: {eventTypeId}");
                                    return eventTypeId;
                                }
                            }
                        }
                    }
                    
                    // DebugLogger.Log($"⚠️ No matching event found for: '{eventName}'");
                    return null;
                }
                else
                {
                    DebugLogger.Log($"❌ Events API request failed: {response.StatusCode}");
                    return null;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"❌ Error in GetEventTypeIdByNameAsync: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// AI Bridge 이벤트 타입과 G-Core eventName이 매칭되는지 확인
        /// </summary>
        /// <param name="aiEventType">AI Bridge 이벤트 타입 (예: "person_detected")</param>
        /// <param name="gcoreEventName">G-Core eventName (예: "AIBridge Event", "Person Detection")</param>
        /// <returns>매칭 여부</returns>
        private bool IsEventNameMatch(string aiEventType, string? gcoreEventName)
        {
            if (string.IsNullOrEmpty(gcoreEventName))
                return false;

            var normalizedAI = aiEventType.ToLowerInvariant().Replace("_", " ");
            var normalizedGCore = gcoreEventName.ToLowerInvariant();

            // 직접 매칭
            if (normalizedGCore.Contains(normalizedAI))
                return true;

            // 키워드 기반 매칭
            if (normalizedAI.Contains("person") && normalizedGCore.Contains("person"))
                return true;
            if (normalizedAI.Contains("vehicle") && normalizedGCore.Contains("vehicle"))
                return true;
            if (normalizedAI.Contains("face") && normalizedGCore.Contains("face"))
                return true;
            if (normalizedAI.Contains("motion") && normalizedGCore.Contains("motion"))
                return true;
            if (normalizedAI.Contains("aibridge") && normalizedGCore.Contains("aibridge"))
                return true;

            return false;
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }

    /// <summary>
    /// G-Core MediaChannel API 응답을 위한 헬퍼 클래스 (G-Core API 스펙에 맞춤)
    /// </summary>
    public class MediaChannel
    {
        public string NodeId { get; set; } = "";
        public long GlobalChannelNumber { get; set; }
        public long MediaChannelId { get; set; }
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public bool IsTelecontrol { get; set; }
        public string? Location { get; set; }
        
        // 편의를 위한 속성들
        public int Id => (int)MediaChannelId;
        public string Source => NodeId; // NodeId를 Source로 사용
    }

    public class HardwareModule
    {
        public string RegNode { get; set; } = "";
        public string? SerialNumber { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? SubType { get; set; }
        public bool Active { get; set; }
    }


    /// <summary>
    /// AI 탐지 결과 클래스
    /// </summary>
    public class Detection
    {
        public string Class { get; set; } = "";
        public float Confidence { get; set; }
        public BoundingBox BoundingBox { get; set; } = new();
    }

    /// <summary>
    /// 바운딩 박스 클래스
    /// </summary>
    public class BoundingBox
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
    }
}
