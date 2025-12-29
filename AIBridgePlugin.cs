using Google.Protobuf;
using Microsoft.Extensions.DependencyInjection;
using RemotePlugins.Api.Interfaces;
using RemotePlugins.Api.Structures;
using RemotePlugins.Api.Structures.Enums;
using RemotePlugins.Sdk;
using RemotePlugins.Sdk.Modules;
using SkiaSharp;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NetMQ;
using NetMQ.Sockets;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.IO;
using System.Net.Http.Headers;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using System.Web;
using Google.Protobuf.Collections;
using System;

namespace AIBridgePlugin
{
    public static class DebugLogger
    {
        private static readonly long MaxLogSizeBytes = 2 * 1024 * 1024; // 5 MB
        private static readonly object _debugFileLock = new object();

        public static void Log(string message, string? ip = "N/A")
        {
            try
            {
                lock (_debugFileLock)
                {
                    var debugFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "aibridge_plugin_debug.txt");

                    if (File.Exists(debugFile))
                    {
                        var fileInfo = new FileInfo(debugFile);
                        if (fileInfo.Length > MaxLogSizeBytes)
                        {
                            var lines = File.ReadAllLines(debugFile).ToList();
                            var linesToRemove = (int)(lines.Count * 0.2);
                            lines.RemoveRange(0, linesToRemove);
                            File.WriteAllLines(debugFile, lines);
                        }
                    }
                    
                    File.AppendAllText(debugFile, $"[IP: {ip}] {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} | {message}\n");
                }
            }
            catch (IOException)
            {
                // 파일 접근 실패 시 무시
            }
        }
    }

    public class AIBridgeIndividualSettings : IndividualPluginSettingsBase
    {
        public string AIBridgeIpAddress { get; set; } = "";        
        public string AIBridgeApiUrl { get; set; } = "https://localhost:8443";
        public string AIBridgeZmqUrl { get; set; } = "tcp://localhost:8888";
        public int AIBridgeZmqPort { get; set; } = 8888;
        public string GCoreApiUrl { get; set; } = "https://localhost:13333";
        public string GCoreUsername { get; set; } = "sysadmin";
        public string GCorePassword { get; set; } = "masterkey";
        public string AIBridgeUsername { get; set; } = "admin";
        public string AIBridgePassword { get; set; } = "";
        public int GCoreEventTypeId { get; set; } = 0;
        
    }

    public class AIBridgeIndividualChannelSettings : IndividualChannelSettingsBase
    {
        public string ChannelName { get; set; } = "Sensor";
        public bool IsEnabled { get; set; } = true;
    }

    public class AIBridgePluginFactory : PluginProviderBase<AIBridgePlugin>
    {
        private readonly int _maxImageModules = 8;
        private readonly IFeedbackChannel _feedbackChannel;
        
        public AIBridgePluginFactory()
        {
            _feedbackChannel = new AIBridgeFeedbackChannel();
        }
        
        protected override IBasePluginSettings GetPluginDefaultSettings()
        {
            return PluginSettings.Create<AIBridgeIndividualSettings, AIBridgeIndividualChannelSettings>(_maxImageModules);
        }

        protected override PluginDefinition GetPluginDefinition()
        {
            return new()
            {
                DisplayName = "AIBridge Plugin",
                MaxInstances = 32,
                MaxImageModules = _maxImageModules,
                InputChannels = 0,
                OutputChannels = 0,
                UiApp = "aibridge-ui",
                UiModule = "./AIBridge",
                UiComponent = "AIBridgeComponent"
            };
        }

        protected override IFeedbackChannel? GetFeedbackChannel()
        {
            return _feedbackChannel;
        }
    }

    public class AIBridgeFeedbackChannel : IFeedbackChannel
    {
        public async Task<(ConnectionSettingsFeedback.Types.CameraConnectionStatus status, List<CameraHead> heads, IEnumerable<string> errorMessages)> GetConnectionFeedbackAsync(IBasePluginSettings pluginSettings)
        {
            var settings = (pluginSettings as PluginSettings)?.DeviceSettings?.IndividualSettings as AIBridgeIndividualSettings;
            if (settings == null || string.IsNullOrWhiteSpace(settings.AIBridgeApiUrl) || settings.AIBridgeApiUrl == "https://localhost:8443")
            {
                return (ConnectionSettingsFeedback.Types.CameraConnectionStatus.FeedbackNotSupported, new List<CameraHead>(), new List<string> { "AI Bridge API URL is not configured." });
            }

            try
            {
                var handler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
                };
                using var httpClient = new HttpClient(handler);
                
                var authToken = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{settings.AIBridgeUsername}:{settings.AIBridgePassword}"));
                httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authToken);

                var apiUrl = new Uri(new Uri(settings.AIBridgeApiUrl), "/api/system/info/").ToString();
                var response = await httpClient.GetAsync(apiUrl);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var systemInfo = JsonSerializer.Deserialize<AIBridgeSystemInfo>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                var cameraHeads = new List<CameraHead>();
                if (systemInfo?.Num_ch > 0)
                {
                    for (int i = 0; i < systemInfo.Num_ch; i++)
                    {
                        var cameraHead = new CameraHead
                        {
                            HeadId = i,
                            VideoSourceToken = $"VideoSourceToken-{i}",
                            IsPtz = false,
                            PreviewImage = "",
                            Resolutions = new ImageResolutionListWrapper()
                        };

                        var resolutions = new List<ImageResolution>
                        {
                            new ImageResolution { Width = 1280, Height = 720 }
                        };
                        
                        foreach (var resolution in resolutions)
                        {
                            cameraHead.Resolutions.Value.Add(resolution);
                        }
                        cameraHeads.Add(cameraHead);
                    }
                }
                return (ConnectionSettingsFeedback.Types.CameraConnectionStatus.Success, cameraHeads, new List<string>());
            }
            catch (Exception ex)
            {
                return (ConnectionSettingsFeedback.Types.CameraConnectionStatus.NotReachable, new List<CameraHead>(), new List<string> { ex.Message });
            }
        }
    }

    public class AIBridgeSystemInfo
    {
        public int Num_ch { get; set; }
    }

    public class AIBridgeVcaConfig
    {
        public List<AIBridgeChannelConfig>? Channels { get; set; }
    }

    public class AIBridgeChannelConfig
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public bool Use { get; set; }
    }

    public class AIBridgePlugin : PluginBase
    {
        private GCoreApiClient? _gcoreApiClient;
        
        public ConnectionSettingsFeedback? LastValidationResponse { get; set; }
        private HttpClient _aiBridgeApiClient;
        public static AIBridgeZmqServer? _sharedZmqServer;
        private static readonly object _zmqServerLock = new object();
        private readonly object _gcoreClientLock = new object();
        private readonly string _instanceId;
        private Dictionary<string, int> _eventMappingCache = new Dictionary<string, int>();
        private DateTime _lastEventMappingUpdate = DateTime.MinValue;
        private readonly object _eventMappingLock = new object();

        private readonly ConcurrentDictionary<int, Guid> _channelToModuleIdMap = new();

        private readonly ConcurrentDictionary<Guid, AIBridgeModule> _imageModules = new();
        
        private readonly List<AIBridgeModule> _registeredModules = new();
        
        // private HttpListener? _eventHttpServer;

        public AIBridgePlugin()
        {            
            _aiBridgeApiClient = new HttpClient();
            
            _gcoreApiClient = new GCoreApiClient("https://localhost:15333", "admin", "password");
            
            AddModuleCapability<IImageModule, AIBridgeModule>();
        }

        protected override void OnSettingsChanged()
        {
            base.OnSettingsChanged();
            
            if (PluginSettings != null)
            {
                
                if (PluginSettings is PluginSettings ps)
                {
                    
                    if (ps.DeviceSettings != null)
                    {
                    }
                }
            }
            
            var settings = (PluginSettings as PluginSettings)?.DeviceSettings?.IndividualSettings as AIBridgeIndividualSettings;

            lock (_gcoreClientLock)
            {
                if (settings != null)
                {
                    DebugLogger.Log($"🔧 Plugin initialized for AIBridge IP: {settings.AIBridgeIpAddress}, ZMQ Port: {settings.AIBridgeZmqPort}", settings.AIBridgeIpAddress);
                    
                    _gcoreApiClient?.Dispose();
                    _gcoreApiClient = new GCoreApiClient(settings.GCoreApiUrl, settings.GCoreUsername, settings.GCorePassword, settings.AIBridgeIpAddress);
                    
                    _ = Task.Run(() => RefreshEventMappingCacheAsync(settings));
                }
            }

            _ = Task.Run(() => CreateAIBridgeSensors(settings));

            lock (_zmqServerLock)
            {
                try
                {
                    var zmqPort = settings?.AIBridgeZmqPort ?? 8888;
                    // DebugLogger.Log($"🎯 Creating shared ZMQ Server on port {zmqPort} (by IP: {settings?.AIBridgeIpAddress})", settings?.AIBridgeIpAddress);

                    if (_sharedZmqServer == null)
                    {
                        _sharedZmqServer = new AIBridgeZmqServer(zmqPort);
                        _sharedZmqServer.Start();
                        
                        // DebugLogger.Log($"✅ Shared ZMQ Server started on port {zmqPort}", settings?.AIBridgeIpAddress);
                    }
                    else
                    {
                            DebugLogger.Log($"✅ Using EXISTING shared ZMQ Server (requested by IP: {settings?.AIBridgeIpAddress})", settings?.AIBridgeIpAddress);
                    }
                    
                    _sharedZmqServer.RegisterPlugin(this);
                    
                    AssignChannelIdsToModules();
                }
                catch (Exception ex)
                {
                    DebugLogger.Log($"❌ Failed to start shared ZMQ server: {ex.Message}", settings?.AIBridgeIpAddress);
                }
            }

            var cameraHeads = new List<CameraHead>();
            for (int i = 0; i < 8; i++)
            {
                var cameraHead = new CameraHead
                {
                    HeadId = i,
                    VideoSourceToken = $"VideoSourceToken-{i}",
                    IsPtz = false,
                    PreviewImage = $"preview_{i}.jpg"
                };
                cameraHeads.Add(cameraHead);
            }
            
            var response = new ConnectionSettingsFeedback
            {
                Status = ConnectionSettingsFeedback.Types.CameraConnectionStatus.Success,
                CameraHeads = cameraHeads.Count
            };
            
            foreach (var head in cameraHeads)
            {
                response.CameraHeadInformation.Add(head);
            }
            
            LastValidationResponse = response;
            
        }

        private async Task SynchronizeChannelsAsync()
        {
            try
            {
                var response = await _aiBridgeApiClient.GetAsync("/channels");
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync();
                var aiBridgeChannels = JsonSerializer.Deserialize<List<AIBridgeChannelInfo>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) 
                                     ?? new List<AIBridgeChannelInfo>();
                
                foreach (var channel in aiBridgeChannels)
                {
                }
            }
            catch (Exception ex)
            {
            }
        }
        
        public class AIBridgeChannelInfo
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
        }
        
        /// <summary>
        /// 이벤트 매핑 캐시 갱신 (OnSettingsChanged 시점에 호출)
        /// </summary>
        /// <param name="settings">개별 설정</param>
        private async Task RefreshEventMappingCacheAsync(AIBridgeIndividualSettings settings)
        {

            try
            {
                
                if (_gcoreApiClient == null)
                {
                    return;
                }

                var newMappings = await _gcoreApiClient.GetAllEventMappingsAsync();
                
                lock (_eventMappingLock)
                {
                    _eventMappingCache = newMappings ?? new Dictionary<string, int>();
                    _lastEventMappingUpdate = DateTime.Now;
                }
            }
            catch (Exception ex)
            {
            }
        }

        /// <summary>
        /// 캐시된 이벤트 매핑에서 EventTypeId 조회 (실제 이벤트 전송 시 사용)
        /// </summary>
        /// <param name="eventType">AI Bridge 이벤트 타입</param>
        /// <param name="settings">개별 설정</param>
        /// <returns>매핑된 EventTypeId 또는 기본값</returns>
        private int GetEventTypeIdFromCache(string eventType, AIBridgeIndividualSettings? settings)
        {

            try
            {
                lock (_eventMappingLock)
                {
                    
                    if (_eventMappingCache.TryGetValue(eventType, out var cachedId))
                    {
                        return cachedId;
                    }
                    
                    foreach (var mapping in _eventMappingCache)
                    {
                        if (IsEventTypeMatching(eventType, mapping.Key))
                        {
                            return mapping.Value;
                        }
                    }
                }
                
                var defaultId = settings?.GCoreEventTypeId ?? 0;
                return defaultId;
            }
            catch (Exception ex)
            {
                return settings?.GCoreEventTypeId ?? 0;
            }
        }

        private bool IsEventTypeMatching(string aiEventType, string gcoreEventName)
        {
            if (string.IsNullOrEmpty(gcoreEventName))
                return false;

            var normalizedAI = aiEventType.ToLowerInvariant().Replace("_", " ");
            var normalizedGCore = gcoreEventName.ToLowerInvariant();

            if (normalizedGCore.Contains(normalizedAI) || normalizedAI.Contains(normalizedGCore))
                return true;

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
        
        private void AssignChannelIdsToModules()
        {
            try
            {
                List<AIBridgeModule> modules;
                lock (_registeredModules)
                {
                    modules = new List<AIBridgeModule>(_registeredModules);
                }
                
                if (modules.Count == 0)
                {
                    return;
                }

                for (int i = 0; i < modules.Count; i++)
                {
                    var channelNumber = i + 1;
                    var module = modules[i];
                    
                    module.SetAIBridgeChannelId(channelNumber);

                    _channelToModuleIdMap[channelNumber] = module.ModuleId;

                }
                
            }
            catch (Exception ex)
            {
            }
        }

        public AIBridgeModule? GetImageModuleByChannel(int channelNumber)
        {
            try
            {

                if (_channelToModuleIdMap.TryGetValue(channelNumber, out var moduleId))
                {
                    if (_imageModules.TryGetValue(moduleId, out var imageModule))
                    {
                        return imageModule;
                    }
                }

                return null;
            }
            catch (Exception ex)
            {
                // DebugLogger.Log($"🔥 EXCEPTION in GetImageModuleByChannel for Channel {channelNumber}: {ex.Message}\n{ex.StackTrace}\n", "N/A");
                return null;
            }
        }

        public Task<AIBridgeChannelSyncResult> SyncChannelsForUIAsync()
        {
            try
            {
                var channels = new List<ChannelInfo>();
                
                for (int i = 0; i < 8; i++)
                {
                    channels.Add(new ChannelInfo
                    {
                        No = i,
                        Name = $"AIBridge Plugin 1 {i + 1:D3}",
                        Url = $"sensor_{i + 1}"
                    });
                }

                return Task.FromResult(new AIBridgeChannelSyncResult
                {
                    Success = true,
                    TotalChannels = 8,
                    ActiveChannels = 8,
                    Channels = channels,
                    Message = "Using hardcoded 8 sensors (AI Bridge API calls removed)"
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AIBridgeChannelSyncResult
                {
                    Success = false,
                    TotalChannels = 0,
                    ActiveChannels = 0,
                    Channels = new List<ChannelInfo>(),
                    Message = $"Error: {ex.Message}"
                });
            }
        }

        public class AIBridgeVideoSource
        {
            public string[]? Apps { get; set; }
            public bool AuthRequired { get; set; }
            public int BufferingMs { get; set; }
            public string Format { get; set; } = "";
            public string Memo { get; set; } = "";
            public string Name { get; set; } = "";
            public int No { get; set; }
            public int OverPort { get; set; }
            public string Password { get; set; } = "";
            public string SearchType { get; set; } = "";
            public bool Speaker { get; set; }
            public int? State { get; set; }
            public StreamData StreamData { get; set; } = new();
            public string Transport { get; set; } = "";
            public string Url { get; set; } = "";
            public string Username { get; set; } = "";
        }

        public class StreamData
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
        }

        public class AIBridgeChannelSyncResult
        {
            public bool Success { get; set; }
            public int TotalChannels { get; set; }
            public int ActiveChannels { get; set; }
            public List<ChannelInfo> Channels { get; set; } = new();
            public string Message { get; set; } = "";
        }

        public class ChannelInfo
        {
            public int No { get; set; }
            public string Name { get; set; } = "";
            public string Url { get; set; } = "";
            public bool IsActive => !string.IsNullOrEmpty(Url);
        }


        public async Task ProcessEventFromAIBridge(AIBridgeEventPush eventData)
        {
            // DebugLogger.Log($"-> ProcessEventFromAIBridge called. _gcoreApiClient is {(_gcoreApiClient == null ? "NULL" : "NOT NULL")})", "N/A");
            try
            {
                if (_gcoreApiClient == null)
                {
                    return;
                }

                var module = GetImageModuleByChannel(eventData.ChannelIndex);
                if (module == null)
                {
                    DebugLogger.Log($"❓ Could not find ImageModule for ChannelIndex: {eventData.ChannelIndex}. Event processing stopped.", "N/A");
                    return;
                }

                var moduleId = module.ModuleId;

                try
                {
                }
                catch (IOException) { }

                if (eventData.Details != null)
                {
                    var settings = GetIndividualSettings();
                    
                    int eventTypeId;
                    if (eventData.EventTypeId.HasValue && eventData.EventTypeId.Value > 0)
                    {
                        eventTypeId = eventData.EventTypeId.Value;
                    }
                    else
                    {
                        eventTypeId = GetEventTypeIdFromCache(eventData.EventType, settings);
                    }
                    
                    // DebugLogger.Log($"최종 EventTypeId: {eventTypeId} (원본: {eventData.EventTypeId?.ToString() ?? "NULL"}, 타입: '{eventData.EventType}')", "N/A");

                    var detections = new List<Detection>
                    {
                        new Detection
                        {
                            Class = eventData.EventType,
                            Confidence = (float)eventData.Details.Confidence,
                            BoundingBox = new BoundingBox
                            {
                                X = 0,
                                Y = 0,
                                Width = 100,
                                Height = 100
                            }
                        }
                    };
                    
                    try
                    {
                    }
                    catch (IOException) { }
                    
                    DateTime eventTime;
                    if (!DateTime.TryParse(eventData.EventTime, out eventTime))
                    {
                        eventTime = DateTime.UtcNow;
                    }
                    
                    var success = await _gcoreApiClient.SendEventStartAsync(
                        eventData.ChannelIndex, 
                        detections, 
                        eventTime, 
                        eventTypeId,
                        eventData.SourceCameraName,
                        eventData.UserMessage,
                        eventData.DeviceName,
                        eventData.ChannelName,
                        eventData.TmapEventName);
                }
                else
                {
                    try
                    {
                    }
                    catch (IOException) { }
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Log($"🔥 EXCEPTION in ProcessEventFromAIBridge for Channel {eventData.ChannelIndex}: {ex.Message}\n{ex.StackTrace}", "N/A");
            }
        }

        internal void RegisterImageModule(AIBridgeModule module)
        {
            _imageModules.TryAdd(module.ModuleId, module);
            
            lock (_registeredModules)
            {
                _registeredModules.Add(module);
            }            
            AssignChannelIdsToModules();
        }

        internal void UnregisterImageModule(AIBridgeModule module)
        {
            _imageModules.TryRemove(module.ModuleId, out _);
            
            lock (_registeredModules)
            {
                _registeredModules.Remove(module);
            }
        }

        protected override void OnDispose()
        {
            lock (_zmqServerLock)
            {
                _sharedZmqServer?.UnregisterPlugin(this);
            }
            
            _aiBridgeApiClient?.Dispose();
            _gcoreApiClient?.Dispose();
            
            _imageModules.Clear();
            _channelToModuleIdMap.Clear();
        }

        internal AIBridgeIndividualSettings? GetIndividualSettings()
        {
            return (PluginSettings as PluginSettings)?.DeviceSettings?.IndividualSettings as AIBridgeIndividualSettings;
        }

        private async Task<(bool Success, string ErrorMessage)> TestAIBridgeConnectionAsync()
        {
            
            try
            {
                var settings = GetIndividualSettings();
                if (settings == null)
                {
                    return (false, "AI Bridge settings not configured");
                }

                return (true, "");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }


        public void SetPluginSettings(IBasePluginSettings settings)
        {
            
            try
            {
                if (PluginSettings != null)
                {
                    var oldSettings = (PluginSettings as PluginSettings)?.DeviceSettings?.IndividualSettings as AIBridgeIndividualSettings;
                    if (oldSettings != null)
                    {
                    }
                }
                
                var cameraHeads = new List<CameraHead>();
                for (int i = 0; i < 8; i++)
                {
                    var cameraHead = new CameraHead
                    {
                        HeadId = i,
                        VideoSourceToken = $"VideoSourceToken-{i}",
                        IsPtz = false,
                        PreviewImage = $"preview_{i}.jpg"
                    };
                    cameraHeads.Add(cameraHead);
                }
                
                var response = new ConnectionSettingsFeedback
                {
                    Status = ConnectionSettingsFeedback.Types.CameraConnectionStatus.Success,
                    CameraHeads = cameraHeads.Count
                };
                
                foreach (var head in cameraHeads)
                {
                    response.CameraHeadInformation.Add(head);
                }
                
                LastValidationResponse = response;
                
                
                OnSettingsChanged();
                
                if (settings is PluginSettings newPluginSettings)
                {
                    var newIndividualSettings = newPluginSettings.DeviceSettings?.IndividualSettings as AIBridgeIndividualSettings;
                    if (newIndividualSettings != null)
                    {
                    }
                }
                
            }
            catch (Exception ex)
            {
            }
        }
        
        private async Task CreateAIBridgeSensors(AIBridgeIndividualSettings? settings)
        {
            try
            {
                
                if (settings == null)
                {
                    return;
                }

                var (success, errorMessage) = await TestAIBridgeConnectionAsync();
                if (success)
                {
                }
                else
                {
                }

            }
            catch (Exception ex)
            {
            }
        }
    }

    public class AIBridgeModule : ImageModuleBase
    {
        public AIBridgePlugin? _parentPlugin;
        public int _channelNumber;
        private readonly AIBridgeImageStreamer _streamer;

        public AIBridgeModule()
        {
            _streamer = new(this);
        }

        protected override void RegisterSubModules(IList<IBaseModule> modules)
        {
            _parentPlugin = Owner as AIBridgePlugin;
            _parentPlugin?.RegisterImageModule(this);
        }
  
        public void SetAIBridgeChannelId(int channelNumber)
        {
            _channelNumber = channelNumber;
        }

        public override void SetPluginSettings(IBasePluginSettings settings)
        {           
            base.SetPluginSettings(settings);
        }

        protected override void OnDispose()
        {
            _parentPlugin?.UnregisterImageModule(this);
        }

        protected override IEnumerable<IImageStreamer> GetImageStreamers()
        {
            return new[] { _streamer };
        }

        protected override void StartStream(Guid streamId)
        {
            DebugLogger.Log($"🚀 G-Core START STREAM request for ModuleId: {ModuleId} (Channel: {_channelNumber}) at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            _streamer.StartStream();
        }

        protected override void StopStream(Guid streamId)
        {
            DebugLogger.Log($"🛑 G-Core STOP STREAM request for ModuleId: {ModuleId} (Channel: {_channelNumber}) at {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            _streamer.StopStream();
        }

        protected override IImageStreamer? SelectStream(string tag, ImageResolution resolution, StreamSelectionBehaviour streamingBehaviour)
        {
            return _streamer;
        }
    }

    public class AIBridgeImageStreamer : IImageStreamer
    {
        public Guid Id { get; } = Guid.NewGuid();

        private readonly IImageStreamProvider _imageModule;
        private bool _streamActive = false;
        private const int _frameDelay = 33;
        private ulong _frameNr = 0;
        private DateTime _lastFrameTime = DateTime.MinValue;

        public AIBridgeImageStreamer(IImageStreamProvider imageModule)
        {
            _imageModule = imageModule;
        }

        private async Task RunStream()
        {
            _streamActive = true;

            while (_streamActive)
            {
                var parentPlugin = (_imageModule as AIBridgeModule)?._parentPlugin;

                if (AIBridgePlugin._sharedZmqServer != null && parentPlugin != null)
                {
                    var channelNumber = GetChannelNumber();
                    var settings = parentPlugin.GetIndividualSettings();
                    var pluginIp = settings?.AIBridgeIpAddress;

                    var videoData = AIBridgePlugin._sharedZmqServer.GetLatestFrameAndClearBuffer(pluginIp, channelNumber);

                    if (videoData != null && videoData.Length > 0)
                    {
                        var frameType = AIBridgeZmqServer.GetFrameType(videoData);
                        _imageModule.PushImage(ByteString.CopyFrom(videoData), ImageCodecType.H264, frameType, Id, DateTimeOffset.Now);
                    }
                    
                    await Task.Delay(_frameDelay);
                }
                else
                {
                    // 서버가 준비되지 않았으면, 재시도 전에 잠시 대기합니다.
                    await Task.Delay(100);
                }
            }
        }
        private int GetChannelNumber()
        {
            var aiBridgeModule = _imageModule as AIBridgeModule;
            return aiBridgeModule?._channelNumber ?? 1;
        }

        public void StartStream()
        {
            if (!_streamActive)
                Task.Run(RunStream);
        }

        public void StopStream()
        {
            _streamActive = false;
        }

        public ImageStreamInfo GetStreamInfo()
        {
            return new()
            {
                Id = Id.Wrap(),
                Resolution = new() { Width = 1920, Height = 1080 }
            };
        }

        public void HandleStreamTask(StreamTask streamTask, ImageResolution requestedResolution) { }

        public void UpdateImageResolution(ImageResolution resolution) { }
    }

    public class AIBridgeZmqServer : IDisposable
    {
        private readonly SubscriberSocket _socket;
        private readonly Dictionary<string, AIBridgeInstance> _instances;
        private readonly Dictionary<string, Queue<VideoQueueItem>> _videoQueues;
        private readonly Dictionary<string, object> _queueLocks;
        private readonly Thread _receiveThread;
        private readonly CancellationTokenSource _cancellationTokenSource;
        private bool _isRunning;
        private static readonly List<AIBridgePlugin> _registeredPlugins = new();
        private static readonly object _pluginsLock = new object();

        public AIBridgeZmqServer(int port)
        {
            _instances = new Dictionary<string, AIBridgeInstance>();
            _videoQueues = new Dictionary<string, Queue<VideoQueueItem>>();
            _queueLocks = new Dictionary<string, object>();
            _cancellationTokenSource = new CancellationTokenSource();

            try
            {
                _socket = new SubscriberSocket();
                _socket.Bind($"tcp://*:{port}");
                _socket.Subscribe("video");
                _socket.Subscribe("event");
                _socket.Subscribe("");
                _receiveThread = new Thread(ReceiveLoop);
            }
            catch (Exception)
            {
                throw;
            }
        }

        public void RegisterPlugin(AIBridgePlugin plugin)
        {
            lock (_pluginsLock)
            {
                if (!_registeredPlugins.Contains(plugin))
                {
                    _registeredPlugins.Add(plugin);
                }
            }
        }

        public void UnregisterPlugin(AIBridgePlugin plugin)
        {
            lock (_pluginsLock)
            {
                _registeredPlugins.Remove(plugin);
            }
        }

        private AIBridgePlugin? FindPluginByIp(string? ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return null;
            
            lock (_pluginsLock)
            {
                // File.AppendAllText(debugFile, $"[LOOKUP] Searching for IP: {ip}. Total registered plugins: {_registeredPlugins.Count}\n");

                foreach (var plugin in _registeredPlugins)
                {
                    var settings = plugin.GetIndividualSettings();
                    var pluginIp = settings?.AIBridgeIpAddress?.Trim();
                    // File.AppendAllText(debugFile, $"[LOOKUP] Checking plugin with IP: {pluginIp ?? "NULL"}\n");

                    if (pluginIp?.Equals(ip.Trim(), StringComparison.OrdinalIgnoreCase) == true)
                    {
                        // File.AppendAllText(debugFile, $"[LOOKUP] Match found for IP: {ip}\n");
                        return plugin;
                    }
                }
                
                // File.AppendAllText(debugFile, $"[LOOKUP] No match found for IP: {ip}\n");
                return null;
            }
        }

        public void Start()
        {
            if (_isRunning) return;
            
            _isRunning = true;
            _receiveThread.Start();
        }

        public void Stop()
        {
            if (!_isRunning) return;
            
            _isRunning = false;
            _cancellationTokenSource.Cancel();
            _receiveThread.Join();
        }

        private void ReceiveLoop()
        {            
            while (_isRunning && !_cancellationTokenSource.Token.IsCancellationRequested)
            {
                try
                {
                    
                    var hasMore = _socket.HasIn;
                    if (hasMore)
                    {
                        try
                        {
                            var message = _socket.ReceiveFrameBytes();
                            var messageStr = System.Text.Encoding.UTF8.GetString(message);
                            
                            if (messageStr.TrimStart().StartsWith("{"))
                            {
                                
                                try
                                {
                                    var eventData = JsonSerializer.Deserialize<AIBridgeEventPush>(messageStr, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                                    
                                    if (eventData != null)
                                    {
                                        string? messageIp = null;
                                        if (eventData.Metadata != null && eventData.Metadata.TryGetValue("ip", out var ipObj))
                                        {
                                            messageIp = ipObj?.ToString()?.Trim();
                                        }
                                        
                                        // File.AppendAllText(debugFile, $"[EVENT] Received single-part event for IP: {messageIp}, Channel: {eventData.ChannelIndex}, Type: {eventData.EventType}\n");

                                        var targetPlugin = FindPluginByIp(messageIp);
                                        if (targetPlugin != null)
                                        {
                                            _ = Task.Run(async () => await targetPlugin.ProcessEventFromAIBridge(eventData));
                                        }
                                    }
                                }
                                catch (JsonException jsonEx)
                                {
                                    DebugLogger.Log($"[ZMQ] JSON Deserialization failed: {jsonEx.Message}. Raw message: {messageStr}", "N/A");
                                }
                                catch (Exception ex)
                                {
                                    DebugLogger.Log($"[ZMQ] Error processing single-part event: {ex.Message}", "N/A");
                                }
                            }
                            else
                            {
                                var frames = new List<byte[]> { message };
                                
                                while (_socket.HasIn)
                                {
                                    var nextFrame = _socket.ReceiveFrameBytes();
                                    frames.Add(nextFrame);
                                }
                                
                                if (frames.Count >= 3)
                                {
                                    var topic = System.Text.Encoding.UTF8.GetString(frames[0]);
                                    var metadataBytes = frames[1];
                                    var videoData = frames[2];
                                    
                                    
                                    ProcessMultipartMessage(topic, metadataBytes, videoData);
                                }
                                else
                                {
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (_isRunning)
                    {
                        try
                        {
                        }
                        catch (IOException) { }
                    }
                }
            }
            
            try
            {
            }
            catch (IOException) { }
        }

        private void ProcessMultipartMessage(string topic, byte[] metadataBytes, byte[] videoData)
        {
            try
            {
                if (topic.StartsWith("video"))
                {
                    var metadataJson = System.Text.Encoding.UTF8.GetString(metadataBytes);
                    var metadataObj = JsonSerializer.Deserialize<VideoMessage>(metadataJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                    if (metadataObj != null)
                    {
                        var messageIp = metadataObj.Ip?.Trim();
                        var targetPlugin = FindPluginByIp(messageIp);

                        if (targetPlugin == null)
                        {
                            // DebugLogger.Log($"⚠️ No plugin registered for IP: {messageIp}, Channel={metadataObj.Channel}", messageIp);
                            return;
                        }

                        var channelNumber = metadataObj.Channel;

                        DateTimeOffset timestamp;
                        if (!DateTimeOffset.TryParse(metadataObj.Timestamp, out timestamp))
                        {
                            timestamp = DateTimeOffset.Now;
                        }

                        var queueItem = new VideoQueueItem
                        {
                            VideoData = videoData,
                            Timestamp = timestamp,
                            ChannelNumber = channelNumber
                        };

                        // File.AppendAllText(debugFile, $"[VIDEO] Received frame for IP: {messageIp}, Channel: {channelNumber}, Size: {videoData.Length} bytes\n");

                        var queueKey = $"{messageIp}:{channelNumber}";
                        lock (GetQueueLock(queueKey))
                        {
                            if (!_videoQueues.TryGetValue(queueKey, out var queue))
                            {
                                queue = new Queue<VideoQueueItem>();
                                _videoQueues[queueKey] = queue;
                            }
                            while (queue.Count >= 128)
                            {
                                queue.Dequeue();
                            }
                                queue.Enqueue(queueItem);
                            }
                    }
                }
                else if (topic.StartsWith("event"))
                {
                    try
                    {
                        var metadataJson = System.Text.Encoding.UTF8.GetString(metadataBytes);
                        var eventData = JsonSerializer.Deserialize<AIBridgeEventPush>(metadataJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (eventData != null)
                        {
                            // DebugLogger.Log($"[ZMQ EVENT PARSED] Received EventTypeId: {eventData.EventTypeId?.ToString() ?? "NULL"}, EventType: '{eventData.EventType}'");

                            string? messageIp = null;
                            if (eventData.Metadata != null && eventData.Metadata.TryGetValue("ip", out var ipObj))
                            {
                                messageIp = ipObj?.ToString()?.Trim();
                            }

                            var targetPlugin = FindPluginByIp(messageIp);

                            if (targetPlugin == null)
                            {
                                // DebugLogger.Log($"⚠️ No plugin registered for IP: {messageIp}, Channel={eventData.ChannelIndex}", messageIp);
                                return;
                            }

                            // File.AppendAllText(debugFile, $"✅ ACCEPTED EVENT: IP={messageIp}, Channel={eventData.ChannelIndex}, Type={eventData.EventType}\n");

                            _ = Task.Run(async () => await targetPlugin.ProcessEventFromAIBridge(eventData));
                        }
                        else
                        {
                        }
                    }
                    catch (Exception ex)
                    {
                    }
                }
                else
                {
                }
            }
            catch (Exception ex)
            {
            }
        }
        
        public class VideoQueueItem
        {
            public byte[] VideoData { get; set; } = Array.Empty<byte>();
            public DateTimeOffset Timestamp { get; set; }
            public int ChannelNumber { get; set; }
        }

        private object GetQueueLock(string queueKey)
        {
            if (!_queueLocks.TryGetValue(queueKey, out var lockObj))
            {
                lockObj = new object();
                _queueLocks[queueKey] = lockObj;
            }
            return lockObj;
        }

        public byte[]? GetLatestFrameAndClearBuffer(string? pluginIp, int channelNumber)
        {
            var channelKey = $"{pluginIp}:{channelNumber}";
            List<VideoQueueItem> frames;

            lock (GetQueueLock(channelKey))
            {
                if (!_videoQueues.TryGetValue(channelKey, out var queue) || queue.Count == 0)
                {
                    return null;
                }

                frames = new List<VideoQueueItem>(queue);
                queue.Clear();
            }

            if (frames.Count == 0)
            {
                return null;
            }

            // 가장 마지막 I-Frame을 찾습니다.
            var lastIFrameIndex = -1;
            for (int i = frames.Count - 1; i >= 0; i--)
            {
                if (GetFrameType(frames[i].VideoData) == FrameType.I)
                {
                    lastIFrameIndex = i;
                    break;
                }
            }
            
            // I-Frame이 있다면 그 프레임을 반환합니다.
            if (lastIFrameIndex != -1)
            {
                return frames[lastIFrameIndex].VideoData;
            }

            // I-Frame이 없다면, 가장 마지막 프레임(아마도 P-Frame)을 반환합니다.
            return frames[frames.Count - 1].VideoData;
        }

        public static FrameType GetFrameType(byte[] frameData)
        {
            if (frameData == null || frameData.Length < 4)
            {
                return FrameType.P;
            }

            // NAL 유닛 시작 코드(0x00000001 또는 0x000001)를 찾습니다.
            for (int i = 0; i <= frameData.Length - 4; i++)
            {
                if (frameData[i] == 0 && frameData[i + 1] == 0 && frameData[i + 2] == 1)
                {
                    return IsKeyFrame(frameData, i + 3);
                }
                if (frameData[i] == 0 && frameData[i + 1] == 0 && frameData[i + 2] == 0 && frameData[i + 3] == 1)
                {
                    return IsKeyFrame(frameData, i + 4);
                }
            }
            
            return FrameType.P; // 기본값으로 P-프레임 처리
        }

        private static FrameType IsKeyFrame(byte[] frameData, int offset)
        {
            if (offset >= frameData.Length)
            {
                return FrameType.P;
            }
            
            var nalUnitType = frameData[offset] & 0x1F;

            // 5: IDR (I-프레임), 7: SPS (시퀀스 파라미터 셋)
            if (nalUnitType == 5 || nalUnitType == 7)
            {
                return FrameType.I;
            }

            return FrameType.P;
        }

        public void Dispose()
        {
            Stop();
            _socket?.Dispose();
            _cancellationTokenSource?.Dispose();
        }
    }


    public class AIBridgeInstance
    {
        public string Id { get; set; } = "";
        public string IpAddress { get; set; } = "";
        public int ZmqPort { get; set; }
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public DateTime RegisteredAt { get; set; }
    }

    public class VideoMessage
    {
        public string Type { get; set; } = "video";
        public int Channel { get; set; }
        public string Timestamp { get; set; } = "";
        public byte[] Data { get; set; } = new byte[0];
        public string? BridgeId { get; set; }
        public string? Ip { get; set; }
    }

    public class EventMessage
    {
        public string Type { get; set; } = "event";
        public int Channel { get; set; }
        public DateTime Timestamp { get; set; }
        public string EventType { get; set; } = "";
        public Dictionary<string, object> EventData { get; set; } = new();
    }

    public class EventDetails
    {
        public double Confidence { get; set; }
        public string Roi { get; set; } = "";
        public Dictionary<string, object> Position { get; set; } = new();
        public string Description { get; set; } = "";
        public string? RuleName { get; set; }
        public List<object> ObjectList { get; set; } = new();
    }


    public class AIBridgeEventPush
    {
        public int? EventTypeId { get; set; }
        public string EventType { get; set; } = "";
        public string ChannelId { get; set; } = "";
        public string EventTime { get; set; } = "";
        public int SourceCameraId { get; set; }
        public string SourceCameraName { get; set; } = "";
        public EventDetails Details { get; set; } = new();
        public int ChannelIndex { get; set; }
        public string EventName { get; set; } = "";
        public long Timestamp { get; set; }
        public Dictionary<string, object> EventDetailsRaw { get; set; } = new();
        public Dictionary<string, object> Metadata { get; set; } = new();
        public string? BridgeId { get; set; }
        public string UserMessage { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string ChannelName { get; set; } = "";
        public string TmapEventName { get; set; } = "";
    }

}