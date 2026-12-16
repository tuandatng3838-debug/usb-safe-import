using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;
using System.Text.Json;
using UsbGuard.Core.Helper;

namespace UsbGuard.Tests;

// Test-only endpoint. The fixture supplies the principal and consent independently of the request.
internal sealed class HelperPipeHost(HelperTransactions transactions, HelperBaseline baseline,
    HelperElevatedContext principal, Func<Guid, (HelperFactorEvidence? Hello, HelperFactorEvidence? Password)> consent,
    bool verifyWindowsPeer)
{
    internal const int MaxRequestBytes = 1024;

    internal async Task ServeOneAsync(string name, CancellationToken cancellationToken)
    {
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync(cancellationToken);

        byte[] payload;
        try
        {
            var header = new byte[sizeof(int)];
            await pipe.ReadExactlyAsync(header, cancellationToken);
            int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            payload = length is > 0 and <= MaxRequestBytes ? new byte[length] : [];
            if (payload.Length > 0)
                await pipe.ReadExactlyAsync(payload, cancellationToken);
        }
        catch (IOException)
        {
            return;
        }

        HelperRunResult result = new(HelperDecision.InvalidRequest, HelperRunStatus.Denied);
        if (payload.Length > 0 && Parse(payload) is { } request)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (verifyWindowsPeer && (!OperatingSystem.IsWindows() || !MatchesWindowsPeer(pipe)))
                result = new(HelperDecision.InvalidPrincipal, HelperRunStatus.Denied);
            else
            {
                var (hello, password) = consent(request.Nonce);
                result = transactions.Execute(request.Scope, principal, baseline, request.Nonce, hello, password);
            }
        }
        await JsonSerializer.SerializeAsync(pipe, result, cancellationToken: cancellationToken);
    }

    [SupportedOSPlatform("windows")]
    bool MatchesWindowsPeer(NamedPipeServerStream pipe)
    {
        string? sid = null;
        try
        {
            // Inspect the last writer only inside this callback. Never fall back to the server token.
            pipe.RunAsClient(() =>
            {
                using var peer = WindowsIdentity.GetCurrent(ifImpersonating: true);
                sid = peer?.User?.Value;
            });
        }
        catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
        return sid is not null && sid == principal.InitiatorSid;
    }

    static Request? Parse(byte[] payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 2 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in document.RootElement.EnumerateObject())
            {
                if (field.Name is not ("operation" or "target" or "baselineVersion" or "transactionId" or "nonce") ||
                    !fields.TryAdd(field.Name, field.Value))
                    return null;
            }
            if (fields.Count != 5 || fields["operation"].ValueKind != JsonValueKind.String ||
                fields["target"].ValueKind != JsonValueKind.String || fields["baselineVersion"].ValueKind != JsonValueKind.String ||
                fields["nonce"].ValueKind != JsonValueKind.String || !fields["nonce"].TryGetGuid(out Guid nonce) || nonce == Guid.Empty)
                return null;

            HelperOperation? operation = fields["operation"].GetString() switch
            {
                "Apply" => HelperOperation.Apply,
                "Verify" => HelperOperation.Verify,
                "Rollback" => HelperOperation.Rollback,
                _ => null
            };
            if (operation is null) return null;

            Guid? transactionId = null;
            var transaction = fields["transactionId"];
            if (operation == HelperOperation.Apply)
            {
                if (transaction.ValueKind != JsonValueKind.Null) return null;
            }
            else
            {
                if (transaction.ValueKind != JsonValueKind.String || !transaction.TryGetGuid(out Guid parsed) || parsed == Guid.Empty)
                    return null;
                transactionId = parsed;
            }
            return new(new(operation.Value, fields["target"].GetString(), fields["baselineVersion"].GetString(),
                transactionId), nonce);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // A syntactically valid string escape can still fail when decoded.
            return null;
        }
    }

    sealed record Request(HelperScope Scope, Guid Nonce);
}
