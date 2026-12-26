using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TutorStudy
{
    // Dedicated per-client local trust store. Pure .NET so it can be exercised
    // offline without a Unity Editor. Every mutation is validated, written
    // atomically and kept fail-closed for unsupported, corrupt or legacy files.
    public static class TutorTrust
    {
        public const string Schema = "tutor-trust-2";
        private const int MaxStoreBytes = 262144;
        private const int MaxClients = 32;
        private const int MaxJsonDepth = 16;
        private static readonly object Gate = new object();
        private static readonly HashSet<string> BlockedStores = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> RevokeAllInSession = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> RevokedClients = new HashSet<string>(StringComparer.Ordinal);

        public enum StoreKind { Missing, Active, Legacy, Unsupported, Corrupt, Blocked, Unavailable }

        [Serializable]
        public class ClientCredential
        {
            public string clientId, trustKey, createdUtc;
        }

        [Serializable]
        public class ClientSummary
        {
            public string clientId, createdUtc;
        }

        [Serializable]
        public class StoreStatus
        {
            public string kind, detail, state;
            public bool configured, migrationRequired, blockedInSession, corrupt, unsupported;
            public int activeClients;
            public ClientSummary[] clients;
        }

        [Serializable]
        public class RevocationResult
        {
            public bool complete;
            public string error;
            public int remainingClients;
        }

        [Serializable]
        public class MigrationResult
        {
            public bool migrated, alreadyCurrent;
            public string sourceKind, error;
        }

        private sealed class ClientRecord
        {
            public string clientId, trustKey, createdUtc;
        }

        private sealed class StoreData
        {
            public int revision;
            public List<ClientRecord> clients = new List<ClientRecord>();
        }

        private sealed class LegacyData
        {
            public bool enabled;
            public string clientId, trustKey, createdUtc;
        }

        private sealed class ReadResult
        {
            public StoreKind kind;
            public StoreData store;
            public LegacyData legacy;
            public string detail = "";
            public StoreKind RawKind;
        }

        public static void ValidateClientId(string clientId)
        {
            string identity = (clientId ?? "").Trim();
            if(identity.Length < 1 || identity.Length > 64)
                throw new ArgumentException("Trust client identity must be 1-64 portable characters.");
            foreach(char c in identity)
            {
                if(!char.IsLetterOrDigit(c) && c != '.' && c != '_' && c != '-' && c != '@')
                    throw new ArgumentException("Trust client identity must be 1-64 portable characters.");
            }
        }

        private static string NormalizeClientId(string clientId)
        {
            ValidateClientId(clientId);
            return (clientId ?? "").Trim();
        }

        private static string CanonicalPath(string path)
        {
            if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Trust store path is required.");
            string full = Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
            return Path.DirectorySeparatorChar == '\\' ? full.ToLowerInvariant() : full;
        }

        private static string ClientKey(string path, string clientId)
        {
            return CanonicalPath(path) + "\u0000" + (clientId ?? "");
        }

        private static bool IsPortableClientId(string value)
        {
            if(string.IsNullOrEmpty(value) || value.Length > 64) return false;
            foreach(char c in value)
                if(!char.IsLetterOrDigit(c) && c != '.' && c != '_' && c != '-' && c != '@') return false;
            return true;
        }

        private static bool IsValidKey(string value)
        {
            if(string.IsNullOrEmpty(value) || value.Length != 64) return false;
            foreach(char c in value)
                if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        private static bool IsValidTimestamp(string value)
        {
            if(string.IsNullOrWhiteSpace(value) || value.Length > 40) return false;
            DateTime parsed;
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out parsed) &&
                parsed.Kind == DateTimeKind.Utc;
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            byte[] a = Encoding.UTF8.GetBytes(left ?? ""), b = Encoding.UTF8.GetBytes(right ?? "");
            int diff = a.Length ^ b.Length;
            int length = Math.Max(a.Length, b.Length);
            for(int i = 0; i < length; i++)
                diff |= (i < a.Length ? a[i] : 0) ^ (i < b.Length ? b[i] : 0);
            return diff == 0;
        }

        private static string NewKey()
        {
            byte[] bytes = new byte[32];
            using(var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        private static string NowUtc()
        {
            return DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }

        // Strict JSON reader: duplicate keys, trailing content, unsafe depth and
        // non-standard values are rejected instead of being silently ignored.
        private sealed class JsonReader
        {
            private readonly string text;
            private int index;
            private int depth;
            private JsonReader(string value) { text = value; }
            public static object Parse(string value)
            {
                if(value == null) throw new FormatException("empty");
                if(value.Length > 0 && value[0] == '\uFEFF') value = value.Substring(1);
                var reader = new JsonReader(value);
                reader.SkipWhitespace();
                object result = reader.ReadValue();
                reader.SkipWhitespace();
                if(reader.index != value.Length) throw new FormatException("trailing");
                return result;
            }
            private void SkipWhitespace()
            {
                while(index < text.Length)
                {
                    char c = text[index];
                    if(c == ' ' || c == '\t' || c == '\r' || c == '\n') index++;
                    else break;
                }
            }
            private object ReadValue()
            {
                SkipWhitespace();
                if(index >= text.Length) throw new FormatException("eof");
                char c = text[index];
                if(c == '{') return ReadObject();
                if(c == '[') return ReadArray();
                if(c == '"') return ReadString();
                if(c == 't') { Expect("true"); return true; }
                if(c == 'f') { Expect("false"); return false; }
                if(c == 'n') { Expect("null"); return null; }
                if(c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                throw new FormatException("value");
            }
            private void Expect(string literal)
            {
                if(index + literal.Length > text.Length || string.CompareOrdinal(text, index, literal, 0, literal.Length) != 0)
                    throw new FormatException("literal");
                index += literal.Length;
            }
            private Dictionary<string, object> ReadObject()
            {
                if(++depth > MaxJsonDepth) throw new FormatException("depth");
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                index++;
                SkipWhitespace();
                if(index < text.Length && text[index] == '}') { index++; depth--; return result; }
                while(true)
                {
                    SkipWhitespace();
                    if(index >= text.Length || text[index] != '"') throw new FormatException("key");
                    string key = ReadString();
                    if(result.ContainsKey(key)) throw new FormatException("duplicate-key");
                    SkipWhitespace();
                    if(index >= text.Length || text[index] != ':') throw new FormatException("colon");
                    index++;
                    result[key] = ReadValue();
                    SkipWhitespace();
                    if(index >= text.Length) throw new FormatException("object");
                    char c = text[index++];
                    if(c == '}') break;
                    if(c != ',') throw new FormatException("comma");
                }
                depth--;
                return result;
            }
            private List<object> ReadArray()
            {
                if(++depth > MaxJsonDepth) throw new FormatException("depth");
                var result = new List<object>();
                index++;
                SkipWhitespace();
                if(index < text.Length && text[index] == ']') { index++; depth--; return result; }
                while(true)
                {
                    result.Add(ReadValue());
                    SkipWhitespace();
                    if(index >= text.Length) throw new FormatException("array");
                    char c = text[index++];
                    if(c == ']') break;
                    if(c != ',') throw new FormatException("comma");
                }
                depth--;
                return result;
            }
            private string ReadString()
            {
                index++;
                var builder = new StringBuilder();
                while(index < text.Length)
                {
                    char c = text[index++];
                    if(c == '"') return builder.ToString();
                    if(c < 0x20) throw new FormatException("control");
                    if(c != '\\') { builder.Append(c); continue; }
                    if(index >= text.Length) throw new FormatException("escape");
                    char escape = text[index++];
                    switch(escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if(index + 4 > text.Length) throw new FormatException("unicode");
                            int code;
                            if(!int.TryParse(text.Substring(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                throw new FormatException("unicode");
                            builder.Append((char)code);
                            index += 4;
                            break;
                        default: throw new FormatException("escape");
                    }
                }
                throw new FormatException("string");
            }
            private object ReadNumber()
            {
                int start = index;
                if(text[index] == '-') index++;
                if(index >= text.Length) throw new FormatException("number");
                if(text[index] == '0') index++;
                else
                {
                    if(text[index] < '1' || text[index] > '9') throw new FormatException("number");
                    while(index < text.Length && text[index] >= '0' && text[index] <= '9') index++;
                }
                bool isFloat = false;
                if(index < text.Length && text[index] == '.')
                {
                    isFloat = true; index++;
                    if(index >= text.Length || text[index] < '0' || text[index] > '9') throw new FormatException("number");
                    while(index < text.Length && text[index] >= '0' && text[index] <= '9') index++;
                }
                if(index < text.Length && (text[index] == 'e' || text[index] == 'E'))
                {
                    isFloat = true; index++;
                    if(index < text.Length && (text[index] == '+' || text[index] == '-')) index++;
                    if(index >= text.Length || text[index] < '0' || text[index] > '9') throw new FormatException("number");
                    while(index < text.Length && text[index] >= '0' && text[index] <= '9') index++;
                }
                string raw = text.Substring(start, index - start);
                if(!isFloat)
                {
                    long whole;
                    if(long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole)) return whole;
                }
                double number;
                if(!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || double.IsNaN(number) || double.IsInfinity(number))
                    throw new FormatException("number");
                return number;
            }
        }

        private static void RequireExactKeys(Dictionary<string, object> obj, string[] keys, string error)
        {
            if(obj.Count != keys.Length) throw new FormatException(error);
            foreach(string key in keys)
                if(!obj.ContainsKey(key)) throw new FormatException(error);
        }

        private static string AsString(Dictionary<string, object> obj, string key)
        {
            object value;
            if(!obj.TryGetValue(key, out value) || !(value is string)) throw new FormatException("field:" + key);
            return (string)value;
        }

        private static bool AsBool(Dictionary<string, object> obj, string key)
        {
            object value;
            if(!obj.TryGetValue(key, out value) || !(value is bool)) throw new FormatException("field:" + key);
            return (bool)value;
        }

        private static int AsRevision(Dictionary<string, object> obj)
        {
            object value;
            if(!obj.TryGetValue("revision", out value) || !(value is long)) throw new FormatException("revision");
            long revision = (long)value;
            if(revision < 1 || revision > int.MaxValue) throw new FormatException("revision");
            return (int)revision;
        }

        private static ReadResult ParseStore(string text)
        {
            var result = new ReadResult();
            object parsed;
            try { parsed = JsonReader.Parse(text); }
            catch(Exception)
            {
                result.kind = StoreKind.Corrupt;
                result.detail = "invalid-json";
                return result;
            }
            var root = parsed as Dictionary<string, object>;
            if(root == null)
            {
                result.kind = StoreKind.Corrupt;
                result.detail = "root-not-object";
                return result;
            }
            object schemaValue;
            if(!root.TryGetValue("schema", out schemaValue))
            {
                bool onlyLegacyKeys = root.Count >= 3 && root.Count <= 4;
                if(onlyLegacyKeys)
                    foreach(string key in root.Keys)
                        if(key != "enabled" && key != "clientId" && key != "trustKey" && key != "createdUtc") onlyLegacyKeys = false;
                if(!onlyLegacyKeys || !root.ContainsKey("enabled") || !root.ContainsKey("clientId") || !root.ContainsKey("trustKey"))
                {
                    result.kind = StoreKind.Unsupported;
                    result.detail = "unrecognized-store-shape";
                    return result;
                }
                try
                {
                    var legacy = new LegacyData {
                        enabled = AsBool(root, "enabled"),
                        clientId = AsString(root, "clientId"),
                        trustKey = AsString(root, "trustKey"),
                        createdUtc = root.ContainsKey("createdUtc") ? AsString(root, "createdUtc") : ""
                    };
                    result.kind = StoreKind.Legacy;
                    result.RawKind = StoreKind.Legacy;
                    result.legacy = legacy;
                    result.detail = "legacy-single-client";
                }
                catch(Exception)
                {
                    result.kind = StoreKind.Corrupt;
                    result.detail = "legacy-fields-invalid";
                }
                return result;
            }
            string schema = schemaValue as string;
            if(schema == null)
            {
                result.kind = StoreKind.Corrupt;
                result.detail = "schema-invalid";
                return result;
            }
            if(!string.Equals(schema, Schema, StringComparison.Ordinal))
            {
                result.kind = StoreKind.Unsupported;
                result.detail = "unsupported-schema";
                return result;
            }
            try
            {
                RequireExactKeys(root, new[] {"schema", "revision", "clients"}, "root-fields");
                int revision = AsRevision(root);
                object clientsValue;
                if(!root.TryGetValue("clients", out clientsValue) || !(clientsValue is List<object>)) throw new FormatException("clients");
                var clients = (List<object>)clientsValue;
                if(clients.Count > MaxClients) throw new FormatException("too-many-clients");
                var records = new List<ClientRecord>();
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach(object item in clients)
                {
                    var client = item as Dictionary<string, object>;
                    if(client == null) throw new FormatException("client");
                    RequireExactKeys(client, new[] {"clientId", "trustKey", "createdUtc"}, "client-fields");
                    string clientId = AsString(client, "clientId");
                    string trustKey = AsString(client, "trustKey");
                    string createdUtc = AsString(client, "createdUtc");
                    if(!IsPortableClientId(clientId) || !IsValidKey(trustKey) || !IsValidTimestamp(createdUtc))
                        throw new FormatException("client-values");
                    if(!ids.Add(clientId)) throw new FormatException("duplicate-client");
                    records.Add(new ClientRecord {clientId = clientId, trustKey = trustKey, createdUtc = createdUtc});
                }
                result.kind = StoreKind.Active;
                result.RawKind = StoreKind.Active;
                result.store = new StoreData {revision = revision, clients = records};
            }
            catch(Exception)
            {
                result.kind = StoreKind.Corrupt;
                result.detail = "store-fields-invalid";
            }
            return result;
        }

        private static ReadResult ReadRaw(string path)
        {
            string canonical = CanonicalPath(path);
            var result = new ReadResult();
            try
            {
                if(Directory.Exists(path))
                {
                    result.kind = StoreKind.Corrupt; result.detail = "path-is-directory"; return result;
                }
                if(!File.Exists(path))
                {
                    result.kind = StoreKind.Missing; result.detail = "missing"; return result;
                }
                FileAttributes attributes = File.GetAttributes(path);
                if((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    result.kind = StoreKind.Unsupported; result.detail = "reparse-point"; return result;
                }
                long length = new FileInfo(path).Length;
                if(length <= 0 || length > MaxStoreBytes)
                {
                    result.kind = StoreKind.Corrupt; result.detail = length <= 0 ? "empty-store" : "store-too-large"; return result;
                }
                string text;
                using(var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using(var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
                    text = reader.ReadToEnd();
                result = ParseStore(text);
            }
            catch(Exception e)
            {
                result.kind = StoreKind.Unavailable;
                result.detail = "unavailable-" + e.GetType().Name;
            }
            if(BlockedStores.Contains(canonical))
            {
                result.RawKind = result.kind;
                result.kind = StoreKind.Blocked;
                result.detail = "blocked-in-session";
            }
            return result;
        }

        private static string EscapeJson(string value)
        {
            if(value == null) return "\"\"";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";
        }

        private static string SerializeStore(StoreData store)
        {
            var builder = new StringBuilder();
            builder.Append("{\n");
            builder.Append("  \"schema\": ").Append(EscapeJson(Schema)).Append(",\n");
            builder.Append("  \"revision\": ").Append(store.revision.ToString(CultureInfo.InvariantCulture)).Append(",\n");
            builder.Append("  \"clients\": [");
            for(int i = 0; i < store.clients.Count; i++)
            {
                ClientRecord client = store.clients[i];
                builder.Append(i == 0 ? "\n" : ",\n");
                builder.Append("    {\n");
                builder.Append("      \"clientId\": ").Append(EscapeJson(client.clientId)).Append(",\n");
                builder.Append("      \"trustKey\": ").Append(EscapeJson(client.trustKey)).Append(",\n");
                builder.Append("      \"createdUtc\": ").Append(EscapeJson(client.createdUtc)).Append("\n");
                builder.Append("    }");
            }
            if(store.clients.Count > 0) builder.Append("\n  ");
            builder.Append("]\n}\n");
            return builder.ToString();
        }

        private static bool SameClients(StoreData left, StoreData right)
        {
            if(left.clients.Count != right.clients.Count) return false;
            for(int i = 0; i < left.clients.Count; i++)
            {
                if(!string.Equals(left.clients[i].clientId, right.clients[i].clientId, StringComparison.Ordinal) ||
                   !string.Equals(left.clients[i].trustKey, right.clients[i].trustKey, StringComparison.Ordinal) ||
                   !string.Equals(left.clients[i].createdUtc, right.clients[i].createdUtc, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static void WriteStore(string path, StoreData store)
        {
            if(store == null) throw new ArgumentNullException("store");
            if(store.revision < 1) throw new InvalidDataException("Trust store revision is invalid.");
            if(store.clients.Count > MaxClients) throw new InvalidDataException("Too many trusted clients.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach(ClientRecord client in store.clients)
            {
                if(!IsPortableClientId(client.clientId) || !IsValidKey(client.trustKey) || !IsValidTimestamp(client.createdUtc))
                    throw new InvalidDataException("Trust store record is invalid.");
                if(!ids.Add(client.clientId)) throw new InvalidDataException("Trust store contains duplicate client identities.");
            }
            string text = SerializeStore(store);
            ReadResult roundTrip = ParseStore(text);
            if(roundTrip.kind != StoreKind.Active || !SameClients(store, roundTrip.store))
                throw new InvalidDataException("Trust store serialization validation failed.");
            string full = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(full);
            if(!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                using(var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if(File.Exists(full))
                {
                    // File.Replace is atomic on the supported Windows editor
                    // platform. Never delete an existing target in a fallback:
                    // an incomplete replacement must fail closed instead.
                    try { File.Replace(temp, full, null); }
                    catch(PlatformNotSupportedException) { throw new InvalidOperationException("Atomic trust store replacement is unavailable on this platform."); }
                }
                else File.Move(temp, full);
            }
            finally
            {
                try { if(File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }

        private static bool NeutralizeStore(string path)
        {
            try
            {
                WriteStore(path, new StoreData {revision = 1, clients = new List<ClientRecord>()});
                return true;
            }
            catch { return false; }
        }

        private static ClientCredential CopyCredential(ClientRecord record)
        {
            if(record == null) return null;
            return new ClientCredential {clientId = record.clientId, trustKey = record.trustKey, createdUtc = record.createdUtc};
        }

        private static bool IsRecordRevokedInSession(string path, ClientRecord client)
        {
            return RevokedClients.Contains(ClientKey(path, client.clientId));
        }

        private static bool HasRevokedClientsInSession(string path)
        {
            string prefix = CanonicalPath(path) + "\u0000";
            foreach(string key in RevokedClients)
                if(key.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        public static StoreStatus GetStatus(string path)
        {
            lock(Gate)
            {
                string canonical = CanonicalPath(path);
                ReadResult read = ReadRaw(path);
                bool storeBlocked = BlockedStores.Contains(canonical);
                var visibleClients = new List<ClientRecord>();
                bool anySessionRevoked = HasRevokedClientsInSession(path);
                if(read.kind == StoreKind.Active && read.store != null)
                {
                    foreach(ClientRecord client in read.store.clients)
                    {
                        if(IsRecordRevokedInSession(path, client)) { anySessionRevoked = true; continue; }
                        visibleClients.Add(client);
                    }
                }
                var status = new StoreStatus {
                    kind = read.kind.ToString(),
                    detail = read.detail ?? "",
                    migrationRequired = read.kind == StoreKind.Legacy,
                    blockedInSession = storeBlocked,
                    corrupt = read.kind == StoreKind.Corrupt,
                    unsupported = read.kind == StoreKind.Unsupported,
                    clients = new ClientSummary[0]
                };
                if(read.kind == StoreKind.Active && read.store != null)
                {
                    status.activeClients = visibleClients.Count;
                    var clients = new List<ClientSummary>();
                    foreach(ClientRecord client in visibleClients)
                        clients.Add(new ClientSummary {clientId = client.clientId, createdUtc = client.createdUtc});
                    status.clients = clients.ToArray();
                }
                status.configured = read.kind == StoreKind.Active && status.activeClients > 0;
                status.state = status.configured ? "configured" : status.migrationRequired ? "migration-required" :
                    status.blockedInSession || anySessionRevoked ? "revoked-in-session" : status.corrupt ? "invalid" :
                    status.unsupported ? "unsupported" : read.kind == StoreKind.Missing ? "missing" : "unavailable";
                return status;
            }
        }

        public static int CountActiveClients(string path)
        {
            return GetStatus(path).activeClients;
        }

        public static bool HasConfiguredTrust(string path)
        {
            return GetStatus(path).configured;
        }

        public static ClientCredential GetFirstActiveClient(string path)
        {
            lock(Gate)
            {
                ReadResult read = ReadRaw(path);
                if(read.kind != StoreKind.Active || read.store == null || read.store.clients.Count == 0) return null;
                foreach(ClientRecord client in read.store.clients)
                    if(!IsRecordRevokedInSession(path, client)) return CopyCredential(client);
                return null;
            }
        }

        public static ClientCredential[] GetActiveClients(string path)
        {
            lock(Gate)
            {
                ReadResult read = ReadRaw(path);
                if(read.kind != StoreKind.Active || read.store == null) return new ClientCredential[0];
                var clients = new List<ClientCredential>();
                foreach(ClientRecord client in read.store.clients)
                    if(!IsRecordRevokedInSession(path, client)) clients.Add(CopyCredential(client));
                return clients.ToArray();
            }
        }

        public static bool IsClientActiveInSession(string path, string clientId)
        {
            if(string.IsNullOrWhiteSpace(clientId)) return false;
            lock(Gate)
            {
                if(BlockedStores.Contains(CanonicalPath(path)) || RevokedClients.Contains(ClientKey(path, clientId))) return false;
                ReadResult read = ReadRaw(path);
                if(read.kind != StoreKind.Active || read.store == null) return false;
                foreach(ClientRecord client in read.store.clients)
                    if(string.Equals(client.clientId, clientId, StringComparison.Ordinal)) return true;
                return false;
            }
        }

        // Authenticate and return the matched canonical client record, or null.
        public static ClientCredential Authenticate(string path, string clientId, string trustKey)
        {
            if(string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(trustKey)) return null;
            lock(Gate)
            {
                string canonical = CanonicalPath(path);
                if(BlockedStores.Contains(canonical) || RevokedClients.Contains(ClientKey(path, clientId))) return null;
                ReadResult read = ReadRaw(path);
                if(read.kind != StoreKind.Active || read.store == null) return null;
                foreach(ClientRecord client in read.store.clients)
                {
                    if(string.Equals(client.clientId, clientId, StringComparison.Ordinal) && FixedTimeEquals(client.trustKey, trustKey))
                        return CopyCredential(client);
                }
                return null;
            }
        }

        public static ClientCredential EnableClient(string path, string clientId)
        {
            string identity = NormalizeClientId(clientId);
            lock(Gate)
            {
                string canonical = CanonicalPath(path);
                ReadResult read = ReadRawWithoutBlock(path);
                if(read.kind == StoreKind.Legacy)
                    throw new InvalidOperationException("Legacy trust store requires explicit migration before enabling clients.");
                if(read.kind == StoreKind.Unsupported || read.kind == StoreKind.Corrupt || read.kind == StoreKind.Unavailable)
                    throw new InvalidDataException("Trust store is not usable: " + read.detail);
                StoreData store;
                if(read.kind == StoreKind.Active && read.store != null)
                {
                    if(RevokeAllInSession.Contains(canonical))
                    {
                        // A previous revoke-all could not be persisted. Rebuilding
                        // from an empty store prevents old credentials from being
                        // resurrected by a later explicit enable.
                        store = new StoreData {revision = 1};
                    }
                    else
                    {
                        store = new StoreData {revision = read.store.revision, clients = new List<ClientRecord>()};
                        foreach(ClientRecord client in read.store.clients)
                        {
                            if(RevokedClients.Contains(ClientKey(path, client.clientId)) &&
                               !string.Equals(client.clientId, identity, StringComparison.Ordinal)) continue;
                            store.clients.Add(new ClientRecord {clientId = client.clientId, trustKey = client.trustKey, createdUtc = client.createdUtc});
                        }
                    }
                }
                else if(read.kind == StoreKind.Missing)
                    store = new StoreData {revision = 1};
                else
                    throw new InvalidDataException("Trust store is not usable: " + read.detail);
                ClientRecord existing = null;
                foreach(ClientRecord client in store.clients)
                    if(string.Equals(client.clientId, identity, StringComparison.Ordinal)) { existing = client; break; }
                if(existing == null && store.clients.Count >= MaxClients)
                    throw new InvalidOperationException("Too many trusted clients; revoke an unused client first.");
                string key = NewKey();
                string created = NowUtc();
                if(existing != null)
                {
                    existing.trustKey = key;
                    existing.createdUtc = created;
                }
                else store.clients.Add(new ClientRecord {clientId = identity, trustKey = key, createdUtc = created});
                store.revision = Math.Max(1, store.revision + 1);
                WriteStore(path, store);
                RevokedClients.Remove(ClientKey(path, identity));
                BlockedStores.Remove(canonical);
                RevokeAllInSession.Remove(canonical);
                return new ClientCredential {clientId = identity, trustKey = key, createdUtc = created};
            }
        }

        private static ReadResult ReadRawWithoutBlock(string path)
        {
            string canonical = CanonicalPath(path);
            bool wasBlocked = BlockedStores.Remove(canonical);
            try { return ReadRaw(path); }
            finally { if(wasBlocked) BlockedStores.Add(canonical); }
        }

        public static MigrationResult MigrateLegacy(string path)
        {
            lock(Gate)
            {
                var result = new MigrationResult();
                string canonical = CanonicalPath(path);
                if(BlockedStores.Contains(canonical))
                {
                    result.error = "store-blocked-in-session";
                    result.sourceKind = StoreKind.Blocked.ToString();
                    return result;
                }
                ReadResult read = ReadRaw(path);
                result.sourceKind = read.kind.ToString();
                if(read.kind == StoreKind.Active)
                {
                    result.alreadyCurrent = true;
                    return result;
                }
                if(read.kind == StoreKind.Missing)
                {
                    result.error = "no-legacy-store";
                    return result;
                }
                if(read.kind != StoreKind.Legacy || read.legacy == null)
                {
                    result.error = "store-not-migratable:" + read.kind;
                    return result;
                }
                LegacyData legacy = read.legacy;
                if(!legacy.enabled)
                {
                    result.error = "legacy-disabled";
                    return result;
                }
                if(!IsPortableClientId(legacy.clientId) || !IsValidKey(legacy.trustKey) ||
                   (legacy.createdUtc.Length > 0 && !IsValidTimestamp(legacy.createdUtc)))
                {
                    result.error = "legacy-invalid-fields";
                    return result;
                }
                string created = legacy.createdUtc.Length > 0 ? legacy.createdUtc : NowUtc();
                var store = new StoreData {revision = 1};
                store.clients.Add(new ClientRecord {clientId = legacy.clientId, trustKey = legacy.trustKey, createdUtc = created});
                try
                {
                    WriteStore(path, store);
                    BlockedStores.Remove(canonical);
                    RevokeAllInSession.Remove(canonical);
                    result.migrated = true;
                    return result;
                }
                catch(Exception e)
                {
                    result.error = "migration-write-failed:" + e.GetType().Name;
                    return result;
                }
            }
        }

        public static RevocationResult RevokeClient(string path, string clientId)
        {
            string identity = NormalizeClientId(clientId);
            lock(Gate)
            {
                string canonical = CanonicalPath(path);
                string key = ClientKey(path, identity);
                RevokedClients.Add(key);
                var result = new RevocationResult {remainingClients = 0};
                ReadResult read = ReadRawWithoutBlock(path);
                if(read.kind == StoreKind.Missing)
                {
                    result.complete = true;
                    return result;
                }
                if(read.kind != StoreKind.Active || read.store == null)
                {
                    // Cannot selectively remove a record from an invalid or legacy
                    // store; the revoked target stays denied in-session and the
                    // caller receives an explicit incomplete revocation.
                    result.complete = false;
                    result.error = "store-not-revocable:" + read.kind;
                    return result;
                }
                bool removed = false;
                var remaining = new StoreData {revision = read.store.revision + 1, clients = new List<ClientRecord>()};
                foreach(ClientRecord client in read.store.clients)
                {
                    if(string.Equals(client.clientId, identity, StringComparison.Ordinal)) { removed = true; continue; }
                    remaining.clients.Add(new ClientRecord {clientId = client.clientId, trustKey = client.trustKey, createdUtc = client.createdUtc});
                }
                result.remainingClients = remaining.clients.Count;
                if(!removed)
                {
                    result.complete = true;
                    if(!RevokeAllInSession.Contains(canonical)) BlockedStores.Remove(canonical);
                    return result;
                }
                string failure = null;
                try
                {
                    if(remaining.clients.Count == 0)
                    {
                        try { File.Delete(path); }
                        catch(Exception e) { failure = e.GetType().Name; }
                        if(File.Exists(path))
                        {
                            if(failure == null) failure = "delete-failed";
                            if(!NeutralizeStore(path) && failure == null) failure = "neutralize-failed";
                        }
                    }
                    else WriteStore(path, remaining);
                }
                catch(Exception e)
                {
                    failure = string.IsNullOrEmpty(failure) ? e.GetType().Name : failure + ";write-" + e.GetType().Name;
                    NeutralizeStore(path);
                }
                if(failure != null)
                {
                    // Keep only the revoked client denied in-session; other
                    // independently trusted clients remain isolated and usable.
                    result.complete = false;
                    result.error = failure;
                }
                else
                {
                    result.complete = true;
                    if(!RevokeAllInSession.Contains(canonical)) BlockedStores.Remove(canonical);
                }
                return result;
            }
        }

        public static RevocationResult RevokeAll(string path)
        {
            lock(Gate)
            {
                string canonical = CanonicalPath(path);
                BlockedStores.Add(canonical);
                RevokeAllInSession.Add(canonical);
                var result = new RevocationResult();
                string failure = null;
                try
                {
                    if(File.Exists(path))
                    {
                        try { File.Delete(path); }
                        catch(Exception e) { failure = e.GetType().Name; }
                        if(File.Exists(path))
                        {
                            if(failure == null) failure = "delete-failed";
                            NeutralizeStore(path);
                        }
                    }
                    if(failure == null) result.complete = true;
                }
                catch(Exception e)
                {
                    failure = e.GetType().Name;
                }
                if(failure != null)
                {
                    result.complete = false;
                    result.error = failure;
                }
                else
                {
                    result.complete = true;
                    BlockedStores.Remove(canonical);
                    RevokeAllInSession.Remove(canonical);
                }
                return result;
            }
        }

        public static void ClearSessionState(string path)
        {
            lock(Gate)
            {
                if(string.IsNullOrWhiteSpace(path)) return;
                string canonical = CanonicalPath(path);
                BlockedStores.Remove(canonical);
                RevokeAllInSession.Remove(canonical);
                string prefix = canonical + "\u0000";
                var remove = new List<string>();
                foreach(string key in RevokedClients)
                    if(key.StartsWith(prefix, StringComparison.Ordinal)) remove.Add(key);
                foreach(string key in remove) RevokedClients.Remove(key);
            }
        }

        public static bool IsStoreBlockedInSession(string path)
        {
            lock(Gate)
            {
                if(string.IsNullOrWhiteSpace(path)) return false;
                return BlockedStores.Contains(CanonicalPath(path));
            }
        }
    }
}
