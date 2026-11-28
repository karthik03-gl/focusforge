using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using FocusForge.Contracts;
using FocusForge.Service.Enforcement;
using FocusForge.Service.Policy;

namespace FocusForge.Service.Ipc;

public sealed class PipeServerWorker(
    ServiceHealthState health,
    PolicyState policy,
    PolicyStore policyStore,
    SystemProcessGuard systemProcessGuard,
    ILogger<PipeServerWorker> logger) : BackgroundService
{
    private const string PipeName = "FocusForge.Service.v1";
    private const int MaxMessageCharacters = 16 * 1024;
    private const int MaxConcurrentConnections = 4;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var concurrency = new SemaphoreSlim(MaxConcurrentConnections, MaxConcurrentConnections);
        var activeHandlers = new HashSet<Task>();
        var sync = new object();

        while (!stoppingToken.IsCancellationRequested)
        {
            await concurrency.WaitAsync(stoppingToken);
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);
                var connectedPipe = pipe;
                pipe = null;
                var handler = Task.Run(async () =>
                {
                    try
                    {
                        await using (connectedPipe)
                        {
                            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                            linked.CancelAfter(RequestTimeout);
                            await HandleConnectionAsync(connectedPipe, linked.Token);
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Named-pipe request failed");
                    }
                    finally
                    {
                        concurrency.Release();
                    }
                }, CancellationToken.None);

                lock (sync) activeHandlers.Add(handler);
                _ = handler.ContinueWith(completed =>
                {
                    lock (sync) activeHandlers.Remove(completed);
                }, TaskScheduler.Default);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                pipe?.Dispose();
                concurrency.Release();
                break;
            }
            catch (Exception exception)
            {
                pipe?.Dispose();
                concurrency.Release();
                logger.LogWarning(exception, "Named-pipe listener failed");
            }
        }

        Task[] pending;
        lock (sync) pending = [.. activeHandlers];
        if (pending.Length > 0) await Task.WhenAll(pending);
    }

    private async Task HandleConnectionAsync(NamedPipeServerStream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(
            stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096, leaveOpen: true);
        await using var writer = new StreamWriter(
            stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 4096, leaveOpen: true) { AutoFlush = true };

        var line = await ReadBoundedLineAsync(reader, cancellationToken);
        if (line is null)
        {
            await WriteAsync(writer, new PipeResponse<object>(1, false, null, "Empty or oversized request"));
            return;
        }

        PipeRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<PipeRequest>(line, JsonOptions);
        }
        catch (JsonException)
        {
            await WriteAsync(writer, new PipeResponse<object>(1, false, null, "Malformed JSON"));
            return;
        }

        if (request is null || request.Version != 1)
        {
            await WriteAsync(writer, new PipeResponse<object>(1, false, null, "Unsupported protocol version"));
            return;
        }

        try
        {
            switch (request.Operation)
            {
                case "health.get":
                    await WriteAsync(writer, new PipeResponse<ServiceHealthContract>(1, true, health.Snapshot()));
                    break;
                case "policy.getSummary":
                    var snapshot = policy.Current;
                    var summary = new { snapshot.Revision, snapshot.SessionActive, RuleCount = snapshot.ApplicationRules.Count };
                    await WriteAsync(writer, new PipeResponse<object>(1, true, summary));
                    break;
                case "policy.getDetails":
                    await WriteAsync(writer, new PipeResponse<object>(
                        1, true, await policyStore.GetDetailsAsync(DateTimeOffset.UtcNow, cancellationToken)));
                    break;
                case "apps.listRunning":
                    await WriteAsync(writer, new PipeResponse<object>(1, true, ListRunningApplications()));
                    break;
                case "attempts.listRecent":
                    await WriteAsync(writer, new PipeResponse<object>(
                        1, true, await policyStore.GetRecentBlockedAttemptsAsync(cancellationToken)));
                    break;
                case "extension.getPolicy":
                    await policyStore.RecordExtensionHeartbeatAsync(cancellationToken);
                    var extensionSnapshot = policy.Current;
                    var extensionSession = await policyStore.GetExtensionSessionAsync(
                        DateTimeOffset.UtcNow, cancellationToken);
                    await WriteAsync(writer, new PipeResponse<ExtensionPolicySnapshot>(1, true, new(
                        extensionSnapshot.Revision,
                        extensionSnapshot.SessionActive,
                        extensionSnapshot.WebsiteRules ?? [],
                        extensionSnapshot.YouTube ?? DefaultYouTubePolicy(),
                        extensionSession.Name,
                        extensionSession.EndsAtUtc)));
                    break;
                case "usage.recordApplication":
                    if (!TryAuthorizeMutation(stream, out var usageIdentity, out var usageAuthorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, usageAuthorizationError));
                        break;
                    }
                    await RecordApplicationUsageAsync(writer, request, usageIdentity!, cancellationToken);
                    break;
                case "usage.recordWebsite":
                    if (!TryAuthorizeMutation(stream, out usageIdentity, out usageAuthorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, usageAuthorizationError));
                        break;
                    }
                    await RecordWebsiteUsageAsync(writer, request, cancellationToken);
                    break;
                case "applicationRule.upsert":
                    if (!TryAuthorizeMutation(stream, out var identity, out var authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await UpsertApplicationRuleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "applicationRule.remove":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await RemoveApplicationRuleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "websiteRule.upsert":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await UpsertWebsiteRuleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "websiteRule.remove":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await RemoveWebsiteRuleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "category.set":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await SetCategoryAsync(writer, request, identity!, cancellationToken);
                    break;
                case "blocklist.import":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await ImportBlocklistAsync(writer, request, identity!, cancellationToken);
                    break;
                case "youtube.setPolicy":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await SetYouTubePolicyAsync(writer, request, identity!, cancellationToken);
                    break;
                case "youtube.addAllowance":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await AddYouTubeAllowanceAsync(writer, request, identity!, cancellationToken);
                    break;
                case "youtube.removeAllowance":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await RemoveYouTubeAllowanceAsync(writer, request, identity!, cancellationToken);
                    break;
                case "schedule.upsert":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await UpsertScheduleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "schedule.remove":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await RemoveScheduleAsync(writer, request, identity!, cancellationToken);
                    break;
                case "attempt.recordWebsite":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await RecordWebsiteAttemptAsync(writer, request, cancellationToken);
                    break;
                case "session.start":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await StartSessionAsync(writer, request, identity!, cancellationToken);
                    break;
                case "session.stop":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    await policyStore.StopActiveSessionAsync(cancellationToken);
                    await RefreshPolicyAsync(cancellationToken);
                    logger.LogInformation("Focus session stopped by {Identity}", identity);
                    await WriteAsync(writer, new PipeResponse<object>(1, true, new { Stopped = true }));
                    break;
                case "protection.setAlwaysOn":
                    if (!TryAuthorizeMutation(stream, out identity, out authorizationError))
                    {
                        await WriteAsync(writer, new PipeResponse<object>(1, false, null, authorizationError));
                        break;
                    }
                    var alwaysOnPayload = RequirePayload(request);
                    if (!alwaysOnPayload.TryGetProperty("enabled", out var alwaysOnElement)
                        || alwaysOnElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        throw new InvalidOperationException("enabled must be true or false.");
                    await policyStore.SetAlwaysOnAsync(alwaysOnElement.GetBoolean(), cancellationToken);
                    await RefreshPolicyAsync(cancellationToken);
                    logger.LogInformation("Always-on protection changed by {Identity}", identity);
                    await WriteAsync(writer, new PipeResponse<object>(1, true, new { Updated = true }));
                    break;
                default:
                    await WriteAsync(writer, new PipeResponse<object>(1, false, null, "Operation is not allowed"));
                    break;
            }
        }
        catch (InvalidOperationException exception)
        {
            await WriteAsync(writer, new PipeResponse<object>(1, false, null, exception.Message));
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new NamedPipeServerStream(
                PipeName, PipeDirection.InOut, 4,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        }

        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(
            PipeName, PipeDirection.InOut, 4,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
            4096, 4096, security);
    }

    private static bool TryAuthorizeMutation(
        NamedPipeServerStream pipe,
        out string? identity,
        out string? error)
    {
        try
        {
            identity = pipe.GetImpersonationUserName();
            if (!string.IsNullOrWhiteSpace(identity)
                && !identity.Equals("ANONYMOUS LOGON", StringComparison.OrdinalIgnoreCase))
            {
                error = null;
                return true;
            }
        }
        catch (InvalidOperationException)
        {
            identity = null;
        }
        catch (IOException)
        {
            identity = null;
        }

        error = "The client identity could not be verified.";
        return false;
    }

    private async Task UpsertApplicationRuleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var executablePath = RequiredString(payload, "executablePath", 1024);
        var fullPath = Path.GetFullPath(executablePath);
        if (!File.Exists(fullPath) || !fullPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Select an existing Windows executable (.exe).");
        }
        var actionName = OptionalString(payload, "action", 16) ?? "block";
        if (!Enum.TryParse<RuleAction>(actionName, ignoreCase: true, out var action))
        {
            throw new InvalidOperationException("Application rule action must be allow or block.");
        }
        if (action == RuleAction.Block && systemProcessGuard.IsProtected(fullPath))
        {
            throw new InvalidOperationException("Windows system applications cannot be blocked.");
        }

        var ruleId = await policyStore.UpsertApplicationRuleAsync(fullPath, action, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Application rule {RuleId} updated by {Identity}", ruleId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { RuleId = ruleId }));
    }

    private async Task RemoveApplicationRuleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        if (!Guid.TryParse(RequiredString(payload, "ruleId", 64), out var ruleId))
        {
            throw new InvalidOperationException("The rule ID is invalid.");
        }
        await policyStore.RemoveApplicationRuleAsync(ruleId, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Application rule {RuleId} removed by {Identity}", ruleId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Removed = true }));
    }

    private async Task StartSessionAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var name = RequiredString(payload, "name", 120);
        if (!payload.TryGetProperty("durationMinutes", out var durationElement)
            || !durationElement.TryGetInt32(out var durationMinutes)
            || durationMinutes is < 1 or > 1440)
        {
            throw new InvalidOperationException("Session duration must be between 1 and 1440 minutes.");
        }
        var locked = payload.TryGetProperty("locked", out var lockedElement)
            && lockedElement.ValueKind is JsonValueKind.True;
        var preset = OptionalString(payload, "preset", 64);
        var goal = OptionalString(payload, "goal", 500);
        var focusMinutes = OptionalInt(payload, "focusMinutes", 0, 240);
        var breakMinutes = OptionalInt(payload, "breakMinutes", 0, 60);
        if ((focusMinutes == 0) != (breakMinutes == 0))
            throw new InvalidOperationException("Focus and break minutes must both be set for cycle mode.");
        var sessionId = await policyStore.StartSessionAsync(
            name, durationMinutes, locked, preset, goal,
            focusMinutes, breakMinutes, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Focus session {SessionId} started by {Identity}", sessionId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { SessionId = sessionId }));
    }

    private async Task UpsertWebsiteRuleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var kindName = RequiredString(payload, "kind", 24);
        if (!Enum.TryParse<WebsiteRuleKind>(kindName, ignoreCase: true, out var kind))
        {
            throw new InvalidOperationException("Website rule kind must be domain, urlPrefix, or wildcard.");
        }
        var value = NormalizeWebsiteRule(kind, RequiredString(payload, "value", 2048));
        var actionName = RequiredString(payload, "action", 16);
        if (!Enum.TryParse<RuleAction>(actionName, ignoreCase: true, out var action))
        {
            throw new InvalidOperationException("Website rule action must be allow or block.");
        }
        var category = OptionalString(payload, "category", 80);
        var ruleId = await policyStore.UpsertWebsiteRuleAsync(kind, value, action, category, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Website rule {RuleId} updated by {Identity}", ruleId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { RuleId = ruleId }));
    }

    private async Task RemoveWebsiteRuleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        if (!Guid.TryParse(RequiredString(payload, "ruleId", 64), out var ruleId))
        {
            throw new InvalidOperationException("The rule ID is invalid.");
        }
        await policyStore.RemoveWebsiteRuleAsync(ruleId, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Website rule {RuleId} removed by {Identity}", ruleId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Removed = true }));
    }

    private async Task SetYouTubePolicyAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var policyName = RequiredString(payload, "policy", 16);
        if (!Enum.TryParse<YouTubeStudyPolicy>(policyName, ignoreCase: true, out var studyPolicy))
        {
            throw new InvalidOperationException("YouTube policy must be off, strict, or guided.");
        }
        if (!payload.TryGetProperty("viewingLimitMinutes", out var limitElement)
            || !limitElement.TryGetInt32(out var viewingLimitMinutes)
            || viewingLimitMinutes is < 5 or > 240)
        {
            throw new InvalidOperationException("Viewing limit must be between 5 and 240 minutes.");
        }
        static bool? OptionalBool(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null) return null;
            return prop.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new InvalidOperationException($"{name} must be true or false.")
            };
        }
        await policyStore.SetYouTubePolicyAsync(
            studyPolicy,
            viewingLimitMinutes,
            OptionalBool(payload, "hideHome"),
            OptionalBool(payload, "hideRecommendations"),
            OptionalBool(payload, "hideComments"),
            OptionalBool(payload, "disableAutoplay"),
            cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("YouTube policy changed by {Identity}", identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Updated = true }));
    }

    private async Task SetCategoryAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var category = RequiredString(payload, "category", 32).ToLowerInvariant();
        if (!payload.TryGetProperty("enabled", out var enabledElement)
            || enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidOperationException("enabled must be true or false.");
        var enabled = enabledElement.GetBoolean();
        await policyStore.SetBuiltInCategoryAsync(category, enabled, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Category {Category} changed by {Identity}", category, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { category, enabled }));
    }

    private async Task ImportBlocklistAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var name = RequiredString(payload, "name", 40);
        var content = RequiredString(payload, "content", 12_000);
        var actionName = RequiredString(payload, "action", 16);
        if (!Enum.TryParse<RuleAction>(actionName, true, out var action))
            throw new InvalidOperationException("Blocklist action must be allow or block.");
        var count = await policyStore.ImportBlocklistAsync(name, content, action, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("Blocklist {Name} imported by {Identity}", name, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Imported = count }));
    }

    private async Task AddYouTubeAllowanceAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var kind = RequiredString(payload, "kind", 16).ToLowerInvariant();
        if (kind is not ("video" or "channel" or "playlist"))
        {
            throw new InvalidOperationException("YouTube allowance kind must be video, channel, or playlist.");
        }
        var contentId = RequiredString(payload, "contentId", 128);
        var validContentId = contentId.All(character => char.IsLetterOrDigit(character) || character is '-' or '_');
        var validChannelAlias = kind == "channel"
            && ((contentId.StartsWith('@')
                    && contentId.Length >= 4
                    && contentId.Skip(1).All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.'))
                || ((contentId.StartsWith("c:", StringComparison.OrdinalIgnoreCase)
                        || contentId.StartsWith("user:", StringComparison.OrdinalIgnoreCase))
                    && contentId[(contentId.IndexOf(':') + 1)..] is { Length: > 0 } alias
                    && alias.All(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.')));
        if (!validContentId && !validChannelAlias)
        {
            throw new InvalidOperationException("The YouTube content ID is invalid.");
        }
        var allowanceId = await policyStore.AddYouTubeAllowanceAsync(kind, contentId, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("YouTube allowance {AllowanceId} added by {Identity}", allowanceId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { AllowanceId = allowanceId }));
    }

    private async Task RecordWebsiteAttemptAsync(
        TextWriter writer,
        PipeRequest request,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var domain = RequiredString(payload, "domain", 253).TrimEnd('.').ToLowerInvariant();
        if (Uri.CheckHostName(domain) is UriHostNameType.Unknown)
        {
            throw new InvalidOperationException("The blocked domain is invalid.");
        }
        Guid? ruleId = null;
        if (payload.TryGetProperty("ruleId", out var ruleElement)
            && ruleElement.ValueKind == JsonValueKind.String
            && Guid.TryParse(ruleElement.GetString(), out var parsedRuleId))
        {
            ruleId = parsedRuleId;
        }
        await policyStore.RecordWebsiteAttemptAsync(domain, ruleId, cancellationToken);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Recorded = true }));
    }

    private async Task RecordApplicationUsageAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var path = Path.GetFullPath(RequiredString(payload, "executablePath", 1024));
        var seconds = RequiredInt(payload, "activeSeconds", 1, 300);
        if (!File.Exists(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Application usage path is invalid.");
        await policyStore.RecordProcessUsageAsync(path, seconds, cancellationToken);
        logger.LogTrace("Recorded application usage from {Identity}", identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Recorded = true }));
    }

    private async Task RecordWebsiteUsageAsync(
        TextWriter writer,
        PipeRequest request,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var domain = RequiredString(payload, "domain", 253).TrimEnd('.').ToLowerInvariant();
        var seconds = RequiredInt(payload, "activeSeconds", 1, 300);
        if (Uri.CheckHostName(domain) is UriHostNameType.Unknown)
            throw new InvalidOperationException("Website usage domain is invalid.");
        await policyStore.RecordWebsiteUsageAsync(domain, seconds, cancellationToken);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Recorded = true }));
    }

    private async Task RemoveYouTubeAllowanceAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        var kind = RequiredString(payload, "kind", 16).ToLowerInvariant();
        if (kind is not ("video" or "channel" or "playlist"))
            throw new InvalidOperationException("YouTube allowance kind is invalid.");
        var contentId = RequiredString(payload, "contentId", 128);
        await policyStore.RemoveYouTubeAllowanceAsync(kind, contentId, cancellationToken);
        await RefreshPolicyAsync(cancellationToken);
        logger.LogInformation("YouTube allowance removed by {Identity}", identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Removed = true }));
    }

    private async Task UpsertScheduleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        Guid? scheduleId = null;
        if (payload.TryGetProperty("scheduleId", out var idElement)
            && idElement.ValueKind == JsonValueKind.String
            && Guid.TryParse(idElement.GetString(), out var parsedId)) scheduleId = parsedId;
        var name = RequiredString(payload, "name", 120);
        var timeZoneId = RequiredString(payload, "timeZoneId", 120);
        var days = RequiredInt(payload, "daysOfWeekMask", 1, 127);
        var start = RequiredInt(payload, "startMinuteOfDay", 0, 1439);
        var duration = RequiredInt(payload, "durationMinutes", 5, 1440);
        var locked = payload.TryGetProperty("locked", out var lockedElement)
            && lockedElement.ValueKind == JsonValueKind.True;
        var id = await policyStore.UpsertScheduleAsync(
            scheduleId, name, timeZoneId, days, start, duration, locked, cancellationToken);
        logger.LogInformation("Schedule {ScheduleId} updated by {Identity}", id, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { ScheduleId = id }));
    }

    private async Task RemoveScheduleAsync(
        TextWriter writer,
        PipeRequest request,
        string identity,
        CancellationToken cancellationToken)
    {
        var payload = RequirePayload(request);
        if (!Guid.TryParse(RequiredString(payload, "scheduleId", 64), out var scheduleId))
            throw new InvalidOperationException("The schedule ID is invalid.");
        await policyStore.RemoveScheduleAsync(scheduleId, cancellationToken);
        logger.LogInformation("Schedule {ScheduleId} removed by {Identity}", scheduleId, identity);
        await WriteAsync(writer, new PipeResponse<object>(1, true, new { Removed = true }));
    }

    private async Task RefreshPolicyAsync(CancellationToken cancellationToken)
    {
        var snapshot = await policyStore.LoadAsync(DateTimeOffset.UtcNow, cancellationToken);
        policy.Replace(snapshot);
        health.PolicyRefreshed(snapshot.Revision);
    }

    private object ListRunningApplications()
    {
        var applications = new Dictionary<string, RunningApplicationItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var path = process.MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(path) || systemProcessGuard.IsProtected(path)) continue;
                    var fullPath = Path.GetFullPath(path);
                    applications.TryAdd(fullPath, new RunningApplicationItem(
                        string.IsNullOrWhiteSpace(process.MainWindowTitle)
                            ? Path.GetFileNameWithoutExtension(fullPath)
                            : process.MainWindowTitle,
                        fullPath));
                }
                catch (Exception exception) when (exception is InvalidOperationException
                    or System.ComponentModel.Win32Exception
                    or NotSupportedException)
                {
                    // Protected processes are intentionally omitted.
                }
            }
        }
        return applications.Values
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .Take(200)
            .ToArray();
    }

    private sealed record RunningApplicationItem(string Name, string ExecutablePath);

    private static JsonElement RequirePayload(PipeRequest request) =>
        request.Payload is { ValueKind: JsonValueKind.Object } payload
            ? payload
            : throw new InvalidOperationException("A JSON object payload is required.");

    private static string RequiredString(JsonElement payload, string propertyName, int maxLength)
    {
        if (!payload.TryGetProperty(propertyName, out var element)
            || element.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException($"{propertyName} is required.");
        }
        var value = element.GetString()?.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            throw new InvalidOperationException($"{propertyName} is invalid.");
        }
        return value;
    }

    private static string? OptionalString(JsonElement payload, string propertyName, int maxLength)
    {
        if (!payload.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException($"{propertyName} is invalid.");
        }
        var value = element.GetString()?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > maxLength) throw new InvalidOperationException($"{propertyName} is invalid.");
        return value;
    }

    private static int RequiredInt(JsonElement payload, string propertyName, int minimum, int maximum)
    {
        if (!payload.TryGetProperty(propertyName, out var element)
            || !element.TryGetInt32(out var value)
            || value < minimum || value > maximum)
            throw new InvalidOperationException($"{propertyName} must be between {minimum} and {maximum}.");
        return value;
    }

    private static int OptionalInt(JsonElement payload, string propertyName, int minimum, int maximum)
    {
        if (!payload.TryGetProperty(propertyName, out var element) || element.ValueKind == JsonValueKind.Null)
            return minimum;
        if (!element.TryGetInt32(out var value) || value < minimum || value > maximum)
            throw new InvalidOperationException($"{propertyName} must be between {minimum} and {maximum}.");
        return value;
    }

    private static string NormalizeWebsiteRule(WebsiteRuleKind kind, string rawValue)
    {
        if (kind == WebsiteRuleKind.Domain)
        {
            var domain = rawValue.Trim().TrimEnd('.').ToLowerInvariant();
            if (domain.StartsWith("*.", StringComparison.Ordinal)) domain = domain[2..];
            if (Uri.CheckHostName(domain) == UriHostNameType.Unknown)
            {
                throw new InvalidOperationException("Enter a valid domain such as example.com.");
            }
            return domain;
        }
        if (kind == WebsiteRuleKind.UrlPrefix
            && (!Uri.TryCreate(rawValue, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https")))
        {
            throw new InvalidOperationException("URL prefix rules must begin with http:// or https://.");
        }
        if (kind == WebsiteRuleKind.Wildcard && !rawValue.Contains('*'))
        {
            throw new InvalidOperationException("Wildcard rules must contain at least one * character.");
        }
        return rawValue;
    }

    private static YouTubePolicyContract DefaultYouTubePolicy() => new(
        YouTubeStudyPolicy.Off, 45, true, true, true, true, [], [], []);

    private static async Task<string?> ReadBoundedLineAsync(
        TextReader reader,
        CancellationToken cancellationToken)
    {
        var buffer = new char[1];
        var result = new StringBuilder();
        while (result.Length <= MaxMessageCharacters)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) return result.Length == 0 ? null : result.ToString();
            if (buffer[0] == '\n') return result.ToString();
            if (buffer[0] != '\r') result.Append(buffer[0]);
        }

        return null;
    }

    private static Task WriteAsync<T>(TextWriter writer, PipeResponse<T> response) =>
        writer.WriteLineAsync(JsonSerializer.Serialize(response, JsonOptions));
}
