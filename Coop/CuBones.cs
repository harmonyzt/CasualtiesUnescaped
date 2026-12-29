using System.Collections.Generic;
using EFT;
using EFT.AssetsManager;
using UnityEngine;

namespace CasualtiesUnescaped.Coop
{
    /// <summary>The bones a ragdoll moves, in the same order in every game, parents before children.</summary>
    internal sealed class CuBones
    {
        internal Transform[] All { get; private set; }

        internal Transform Pelvis { get; private set; }

        /// <summary>Two bodies can only share a pose when this is the same.</summary>
        internal uint Hash { get; private set; }

        /// <summary>Null when the player has no ragdoll parts.</summary>
        internal static CuBones Of(Player player)
        {
            PlayerPoolObject pool = player == null ? null : player.GetComponent<PlayerPoolObject>();
            Transform pelvis = player?.PlayerBones?.Pelvis?.Original;
            if (pool == null || pool.RigidbodySpawners == null || pelvis == null)
            {
                return null;
            }

            var bones = new List<KeyValuePair<int, Transform>>();
            foreach (RigidbodySpawner spawner in pool.RigidbodySpawners)
            {
                if (spawner != null)
                {
                    bones.Add(new KeyValuePair<int, Transform>(Depth(spawner.transform), spawner.transform));
                }
            }

            if (bones.Count == 0 || bones.Count > CuMessage.MaxBones)
            {
                return null;
            }

            bones.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : string.CompareOrdinal(a.Value.name, b.Value.name));
            var all = new Transform[bones.Count];
            uint hash = CuHash.Start;
            for (int i = 0; i < all.Length; i++)
            {
                all[i] = bones[i].Value;
                hash = CuHash.Add(hash, all[i].name);
            }

            return new CuBones
            {
                All = all,
                Pelvis = pelvis,
                Hash = hash
            };
        }

        private static int Depth(Transform bone)
        {
            int depth = 0;
            for (Transform parent = bone.parent; parent != null; parent = parent.parent)
            {
                depth++;
            }

            return depth;
        }
    }

    /// <summary>FNV-1a. The one built into .NET differs from game to game.</summary>
    internal static class CuHash
    {
        internal const uint Start = 2166136261;

        internal static uint Add(uint hash, string text)
        {
            foreach (char letter in text)
            {
                hash = (hash ^ letter) * 16777619;
            }

            return (hash ^ '|') * 16777619;
        }
    }
}
