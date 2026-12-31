using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Unicode;
using System.Text.Json;

namespace Toaba
{
    /// <summary>Writes a record's values by parameter ID for generated code, leaving out nulls and empty collectibles; the overloads without an ID write a list's elements.</summary>
    public sealed class RecordWriter
    {
        static readonly SearchValues<char> Escaped = SearchValues.Create("\"\\\0\u0001\u0002\u0003\u0004\u0005\u0006\u0007\b\t\n\u000b\f\r\u000e\u000f\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001a\u001b\u001c\u001d\u001e\u001f");

        readonly Utf8JsonWriter json;
        byte[] text = new byte[256];
        string? parameter;

        internal RecordWriter(Utf8JsonWriter json) => this.json = json;

        /// <summary>The type of the record being written, which errors name.</summary>
        internal string Record { get; set; } = "";

        public void Text(string id, string? value)
        {
            if (Named(id, value != null))
                Text(value);
        }

        public void Integer(string id, int? value)
        {
            if (Named(id, value.HasValue))
                Integer(value!.Value);
        }

        public void Decimal(string id, double? value)
        {
            if (Named(id, value.HasValue))
                Decimal(value!.Value);
        }

        public void Boolean(string id, bool? value)
        {
            if (Named(id, value.HasValue))
                Boolean(value!.Value);
        }

        public void Time(string id, DateTime? value)
        {
            if (Named(id, value.HasValue))
                Time(value!.Value);
        }

        public void Duration(string id, TimeSpan? value)
        {
            if (Named(id, value.HasValue))
                Duration(value!.Value);
        }

        public void Reference<T>(string id, Ref<T> value) where T : class, IGameDataDocument
        {
            if (Named(id, value.Number != 0))
                Reference(value);
        }

        public void Collectibles(string id, Collectibles value)
        {
            if (Named(id, value.Count > 0))
                Collectibles(value);
        }

        public void Component<T>(string id, T? value, Action<T, RecordWriter> write) where T : GameDataComponent
        {
            if (Named(id, value != null))
                Component(value, write);
        }

        public void List<T>(string id, IReadOnlyList<T>? values, Action<T, RecordWriter> write)
        {
            if (!Named(id, values != null))
                return;
            json.WriteStartArray();
            for (var i = 0; i < values!.Count; i++)
            {
                parameter = id;
                write(values[i], this);
            }
            json.WriteEndArray();
        }

        /// <summary>Escaped as the server escapes it: only quotes, backslashes and control characters.</summary>
        public void Text(string? value)
        {
            if (value == null)
            {
                json.WriteNullValue();
                return;
            }
            if (value.Contains('\0'))
                throw Unwritable("a NUL character");
            if (text.Length < value.Length * 6 + 2)
                text = new byte[value.Length * 6 + 2];
            var at = 0;
            text[at++] = (byte)'"';
            for (var rest = value.AsSpan(); ; rest = rest[1..])
            {
                var escaped = rest.IndexOfAny(Escaped);
                var plain = escaped < 0 ? rest : rest[..escaped];
                if (Utf8.FromUtf16(plain, text.AsSpan(at), out _, out var written, replaceInvalidSequences: false) != OperationStatus.Done)
                    throw Unwritable("half of a surrogate pair");
                at += written;
                if (escaped < 0)
                    break;
                rest = rest[escaped..];
                text[at++] = (byte)'\\';
                text[at++] = rest[0] switch
                {
                    '"' => (byte)'"',
                    '\\' => (byte)'\\',
                    '\b' => (byte)'b',
                    '\t' => (byte)'t',
                    '\n' => (byte)'n',
                    '\f' => (byte)'f',
                    '\r' => (byte)'r',
                    _ => (byte)'u',
                };
                if (text[at - 1] == (byte)'u')
                {
                    at += Copy("00"u8, text.AsSpan(at));
                    text[at++] = "0123456789ABCDEF"u8[rest[0] >> 4];
                    text[at++] = "0123456789ABCDEF"u8[rest[0] & 0xF];
                }
            }
            text[at++] = (byte)'"';
            json.WriteRawValue(text.AsSpan(0, at), skipInputValidation: true);
        }

        public void Integer(int value) => json.WriteNumberValue(value);

        /// <summary>The shortest form that reads back, in the server's notation: 5.0, 1.0e21, 1.0e-5.</summary>
        public void Decimal(double value)
        {
            if (!double.IsFinite(value))
                throw Unwritable("NaN or an infinity");
            Span<byte> shortest = stackalloc byte[32];
            Span<byte> number = stackalloc byte[32];
            value.TryFormat(shortest, out var length, "R", CultureInfo.InvariantCulture);
            var e = shortest[..length].IndexOf((byte)'E');
            var mantissa = shortest[..(e < 0 ? length : e)];
            mantissa.CopyTo(number);
            var at = mantissa.Length;
            if (!mantissa.Contains((byte)'.'))
                at += Copy(".0"u8, number[at..]);
            if (e >= 0)
            {
                number[at++] = (byte)'e';
                if (shortest[e + 1] == (byte)'-')
                    number[at++] = (byte)'-';
                at += Copy(shortest[(e + 2)..length].TrimStart((byte)'0'), number[at..]);
            }
            json.WriteRawValue(number[..at], skipInputValidation: true);
        }

        public void Boolean(bool value) => json.WriteBooleanValue(value);

        /// <summary>A date and time in RFC 3339, as UTC.</summary>
        public void Time(DateTime value)
        {
            var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
            Span<byte> time = stackalloc byte[40];
            utc.TryFormat(time, out var written, GameDataValue.TimeFormat, CultureInfo.InvariantCulture);
            json.WriteStringValue(time[..written]);
        }

        /// <summary>Whole seconds.</summary>
        public void Duration(TimeSpan value) => json.WriteNumberValue(value.Ticks / TimeSpan.TicksPerSecond);

        public void Reference<T>(Ref<T> value) where T : class, IGameDataDocument => json.WriteNumberValue(value.Number);

        /// <summary>Each collectible's number and quantity.</summary>
        public void Collectibles(Collectibles value)
        {
            json.WriteStartArray();
            foreach (var held in value)
            {
                if (held.Quantity > int.MaxValue)
                    throw Unwritable($"a quantity over {int.MaxValue}");
                json.WriteStartObject();
                json.WriteNumber("collectible", held.Number);
                json.WriteNumber("quantity", held.Quantity);
                json.WriteEndObject();
            }
            json.WriteEndArray();
        }

        public void Component<T>(T? value, Action<T, RecordWriter> write) where T : GameDataComponent
        {
            if (value == null)
            {
                json.WriteNullValue();
                return;
            }
            json.WriteStartObject();
            write(value, this);
            json.WriteEndObject();
        }

        bool Named(string id, bool present)
        {
            if (!present)
                return false;
            parameter = id;
            json.WritePropertyName(id);
            return true;
        }

        static int Copy(ReadOnlySpan<byte> from, Span<byte> to)
        {
            from.CopyTo(to);
            return from.Length;
        }

        ToabaException Unwritable(string held) =>
            new ToabaException(ErrorCodes.RecordUnwritable, $"The {Record} record's parameter {parameter} holds {held}, which can't be stored.");
    }
}
