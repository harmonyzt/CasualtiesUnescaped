using System;
using System.IO;

namespace CasualtiesUnescaped.Coop
{
    internal enum CuMessageKind : byte
    {
        /// <summary>Client to host: here I am, this is what I run.</summary>
        Hello,

        /// <summary>Host to client: the answer, and whether effects are shared.</summary>
        Welcome,

        /// <summary>How a limp body lies right now.</summary>
        Pose,

        /// <summary>The player has the body back.</summary>
        BodyEnd,

        /// <summary>The voice is silent, or no longer.</summary>
        Voice,

        /// <summary>It will come out in a few seconds.</summary>
        VomitSoon,

        Vomit,
        VomitStop,
        Puddle,
        Sound,

        /// <summary>For the host, which runs the bots: they leave this player alone, or no longer.</summary>
        Truce,

        /// <summary>From the host, which runs the bots: many of them are after this player, or no longer.</summary>
        Horror
    }

    internal struct CuVector
    {
        internal float X;
        internal float Y;
        internal float Z;

        internal CuVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    internal struct CuTurn
    {
        internal float X;
        internal float Y;
        internal float Z;
        internal float W;
    }

    /// <summary>
    /// One message between games. All kinds share this class, each writes only its own fields.
    /// Touches nothing of Unity's or the game's.
    /// </summary>
    internal sealed class CuMessage
    {
        /// <summary>Raise with every change to what is written below, and to the order of <see cref="CuSounds.Shared"/>.</summary>
        internal const ushort Protocol = 4;

        internal const int MaxBones = 40;

        internal CuMessageKind Kind;

        /// <summary>The player it is about. Not used by Hello and Welcome.</summary>
        internal int Player;

        // Hello and Welcome.
        internal ushort Version = Protocol;
        internal string Mod = string.Empty;
        internal uint Effects;

        /// <summary>
        /// Hello: send me what is going on. Welcome: effects are shared. Voice: silent. Truce: begins. Horror: begins. Pose: the body lies still.
        /// </summary>
        internal bool Flag;

        // Pose and BodyEnd. A new number each time a player goes limp, so that a late pose cannot start it again.
        internal byte Limp;

        /// <summary>Counts the poses of one limp, since they can arrive in any order.</summary>
        internal ushort Step;

        internal uint Bones;
        internal CuVector Point;
        internal CuTurn[] Turns = Array.Empty<CuTurn>();

        // Vomit and Puddle.
        internal bool Blood;

        /// <summary>The sender shows no puddle, so everyone makes one of their own.</summary>
        internal bool OwnPuddle;

        internal float Half;
        internal float Angle;
        internal byte Look;

        // Sound.
        internal byte Sound;
        internal float Volume;

        /// <summary>
        /// The first pose and the one at rest must arrive. Losing one in between shows for a moment at most.
        /// </summary>
        internal bool MustArrive => Kind != CuMessageKind.Pose || Flag || Step == 1;

        internal byte[] ToBytes()
        {
            using (var stream = new MemoryStream(160))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)Kind);
                if (Kind == CuMessageKind.Hello || Kind == CuMessageKind.Welcome)
                {
                    // Read by every version, so this part must never change.
                    writer.Write(Version);
                    writer.Write(Mod ?? string.Empty);
                    writer.Write(Effects);
                    writer.Write(Flag);
                    return Done(writer, stream);
                }

                writer.Write(Player);
                switch (Kind)
                {
                    case CuMessageKind.Pose:
                        writer.Write(Limp);
                        writer.Write(Step);
                        writer.Write(Flag);
                        writer.Write(Bones);
                        Write(writer, Point);
                        writer.Write((byte)Turns.Length);
                        foreach (CuTurn turn in Turns)
                        {
                            Write(writer, turn);
                        }

                        break;
                    case CuMessageKind.BodyEnd:
                        writer.Write(Limp);
                        break;
                    case CuMessageKind.Voice:
                    case CuMessageKind.Truce:
                    case CuMessageKind.Horror:
                        writer.Write(Flag);
                        break;
                    case CuMessageKind.VomitSoon:
                        writer.Write(Blood);
                        break;
                    case CuMessageKind.Vomit:
                        writer.Write(Blood);
                        writer.Write(OwnPuddle);
                        break;
                    case CuMessageKind.Puddle:
                        writer.Write(Blood);
                        Write(writer, Point);
                        writer.Write(Half);
                        writer.Write(Angle);
                        writer.Write(Look);
                        break;
                    case CuMessageKind.Sound:
                        writer.Write(Sound);
                        writer.Write(Volume);
                        break;
                }

                return Done(writer, stream);
            }
        }

        /// <summary>Null when it makes no sense. Never throws.</summary>
        internal static CuMessage Read(byte[] bytes)
        {
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(bytes ?? Array.Empty<byte>())))
                {
                    var message = new CuMessage
                    {
                        Kind = (CuMessageKind)reader.ReadByte()
                    };
                    message.ReadBody(reader);
                    return message.IsSane() ? message : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void ReadBody(BinaryReader reader)
        {
            if (Kind == CuMessageKind.Hello || Kind == CuMessageKind.Welcome)
            {
                Version = reader.ReadUInt16();
                Mod = reader.ReadString();
                Effects = reader.ReadUInt32();
                Flag = reader.ReadBoolean();
                return;
            }

            Player = reader.ReadInt32();
            switch (Kind)
            {
                case CuMessageKind.Pose:
                    Limp = reader.ReadByte();
                    Step = reader.ReadUInt16();
                    Flag = reader.ReadBoolean();
                    Bones = reader.ReadUInt32();
                    Point = ReadVector(reader);
                    int count = reader.ReadByte();
                    if (count > MaxBones)
                    {
                        throw new InvalidDataException();
                    }

                    Turns = new CuTurn[count];
                    for (int i = 0; i < count; i++)
                    {
                        Turns[i] = ReadTurn(reader);
                    }

                    break;
                case CuMessageKind.BodyEnd:
                    Limp = reader.ReadByte();
                    break;
                case CuMessageKind.Voice:
                case CuMessageKind.Truce:
                case CuMessageKind.Horror:
                    Flag = reader.ReadBoolean();
                    break;
                case CuMessageKind.VomitSoon:
                    Blood = reader.ReadBoolean();
                    break;
                case CuMessageKind.Vomit:
                    Blood = reader.ReadBoolean();
                    OwnPuddle = reader.ReadBoolean();
                    break;
                case CuMessageKind.VomitStop:
                    break;
                case CuMessageKind.Puddle:
                    Blood = reader.ReadBoolean();
                    Point = ReadVector(reader);
                    Half = reader.ReadSingle();
                    Angle = reader.ReadSingle();
                    Look = reader.ReadByte();
                    break;
                case CuMessageKind.Sound:
                    Sound = reader.ReadByte();
                    Volume = reader.ReadSingle();
                    break;
                default:
                    throw new InvalidDataException();
            }
        }

        private bool IsSane()
        {
            return float.IsFinite(Point.X) && float.IsFinite(Point.Y) && float.IsFinite(Point.Z) && float.IsFinite(Angle) && Half >= 0f && Half < 5f && Volume >= 0f
                   && Volume <= 2f;
        }

        private static byte[] Done(BinaryWriter writer, MemoryStream stream)
        {
            writer.Flush();
            return stream.ToArray();
        }

        private static void Write(BinaryWriter writer, CuVector vector)
        {
            writer.Write(vector.X);
            writer.Write(vector.Y);
            writer.Write(vector.Z);
        }

        private static CuVector ReadVector(BinaryReader reader)
        {
            return new CuVector(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        private const float Largest = 0.70710678f;

        /// <summary>Seven bytes: the three smaller parts, and which one was left out.</summary>
        private static void Write(BinaryWriter writer, CuTurn turn)
        {
            Span<float> parts = stackalloc float[] { turn.X, turn.Y, turn.Z, turn.W };
            int largest = 0;
            for (int i = 1; i < 4; i++)
            {
                if (Math.Abs(parts[i]) > Math.Abs(parts[largest]))
                {
                    largest = i;
                }
            }

            // A turn and its negative are the same turn, so the missing part can always be positive.
            float sign = parts[largest] < 0f ? -1f : 1f;
            writer.Write((byte)largest);
            for (int i = 0; i < 4; i++)
            {
                if (i != largest)
                {
                    writer.Write((short)Math.Round(Math.Clamp(parts[i] * sign / Largest, -1f, 1f) * short.MaxValue));
                }
            }
        }

        private static CuTurn ReadTurn(BinaryReader reader)
        {
            int largest = reader.ReadByte();
            if (largest > 3)
            {
                throw new InvalidDataException();
            }

            Span<float> parts = stackalloc float[4];
            float sum = 0f;
            for (int i = 0; i < 4; i++)
            {
                if (i != largest)
                {
                    parts[i] = reader.ReadInt16() / (float)short.MaxValue * Largest;
                    sum += parts[i] * parts[i];
                }
            }

            parts[largest] = MathF.Sqrt(Math.Max(0f, 1f - sum));
            return new CuTurn
            {
                X = parts[0],
                Y = parts[1],
                Z = parts[2],
                W = parts[3]
            };
        }
    }
}
