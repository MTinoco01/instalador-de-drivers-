using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Text.Json.Serialization;

namespace Core;

public record Issue(string Field, string Domain, uint Code);
public record Token(string Raw, string Canonical, int Ordinal);
public record Host(string Architecture, string Version, uint? Sku);
public enum Presence { Unknown, Present, Absent }

public sealed class Device
{
    public required string InstanceId { get; init; }
    public DateTimeOffset ObservedUtc { get; init; } = DateTimeOffset.UtcNow;
    public Dictionary<string,string> Sources { get; init; } = new();
    public List<Issue> Issues { get; init; } = [];
    public string? FriendlyName { get; init; }
    public string? Description { get; init; }
    public string? BusDescription { get; init; }
    public string Name => FriendlyName ?? BusDescription ?? Description ?? InstanceId;
    public string? ClassName { get; init; }
    public Guid ClassGuid { get; init; }
    public string? Manufacturer { get; init; }
    public string? Provider { get; init; }
    public string? InfPath { get; init; }
    public string? InfSection { get; init; }
    public string? DriverVersion { get; init; }
    public long? DriverFileTime { get; init; }
    public DateOnly? DriverDate => DriverFileTime is long t ? DateOnly.FromDateTime(DateTime.FromFileTimeUtc(t)) : null;
    public string? MatchingDeviceId { get; init; }
    public uint? DriverRank { get; init; }
    public string? Service { get; init; }
    public string? Parent { get; init; }
    public Guid? ContainerId { get; init; }
    public string? Enumerator { get; init; }
    public string[] Locations { get; init; } = [];
    public uint? Capabilities { get; init; }
    public bool? NoDisplay => Capabilities is uint c ? (c & 0x40000000) != 0 : null;
    public string[] HardwareIds { get; init; } = [];
    public string[] CompatibleIds { get; init; } = [];
    public Token[] HardwareKeys => Codec.Keys(HardwareIds);
    public Token[] CompatibleKeys => Codec.Keys(CompatibleIds);
    public bool? ReportedPresent { get; init; }
    public bool InAll { get; set; }
    public bool InPresent { get; set; }
    public Presence Presence { get; set; }
    public uint ConfigRet { get; init; }
    public uint? DevNodeStatus { get; init; }
    public uint? RawProblem { get; init; }
    public uint? PropertyProblem { get; init; }
    public uint? ProblemStatusNt { get; init; }
    public uint? ActiveProblem => ConfigRet == 0 && DevNodeStatus is uint s && (s & 0x400) != 0 ? RawProblem : null;
    public string Diagnosis => Presence switch
    {
        Presence.Unknown => "Presença indeterminada",
        Presence.Absent => "Ausente",
        _ when ConfigRet != 0 || DevNodeStatus is null => "Falha na leitura do estado",
        _ => ActiveProblem switch
        {
            null => "Sem problema PnP ativo",
            28 => "28 · Driver ausente ou instalação malsucedida",
            43 => "43 · Falha relatada pelo dispositivo ou driver",
            22 => "22 · Desabilitado",
            45 => "45 · Desconectado",
            10 => "10 · Falha ao iniciar",
            31 => "31 · Falha ao adicionar o dispositivo",
            39 => "39 · Falha ao carregar o driver",
            var n => $"{n} · Problema PnP"
        }
    };
}

public sealed record Snapshot(Guid Generation, DateTimeOffset StartedUtc, DateTimeOffset FinishedUtc,
    Host Host, Device[] Devices, List<Issue> Issues)
{
    public int ErrorCount => Issues.Count + Devices.Sum(d => d.Issues.Count);
}

internal static class Codec
{
    static readonly UnicodeEncoding Utf16 = new(false, false, true);
    public static string Text(byte[] data)
    {
        var s = Utf16.GetString(data);
        if (!s.EndsWith('\0') || s.IndexOf('\0') != s.Length - 1) throw new InvalidDataException();
        return s[..^1];
    }
    public static string[] Multi(byte[] data)
    {
        var s = Utf16.GetString(data);
        if (s is "\0" or "\0\0") return [];
        if (!s.EndsWith("\0\0", StringComparison.Ordinal)) throw new InvalidDataException();
        var values = s[..^2].Split('\0');
        if (values.Any(string.IsNullOrEmpty)) throw new InvalidDataException();
        return values;
    }
    public static Token[] Keys(string[] ids)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return ids.Select((id,i) => new Token(id,id.ToUpperInvariant(),i)).Where(t => seen.Add(t.Raw)).ToArray();
    }
}
