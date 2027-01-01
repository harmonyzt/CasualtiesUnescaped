using System;
using BepInEx.Logging;
using EFT;
using EFT.InputSystem;
using EFT.InventoryLogic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Depressed and worse: opening the inventory, reloading, healing from a quick slot and the first step take a
    /// moment, and now and then you just refuse. A held back key is pressed again later through the game's own input,
    /// so its rules apply. After any error everything works as usual.
    /// </summary>
    internal sealed class CuUnwilling
    {
        private const int FirstTier = 3;
        private const float SpeechDelay = 0.25f;

        private struct Held
        {
            internal bool Waiting;
            internal ECommand Command;
            internal float At;
        }

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuReluctance _mind = new CuReluctance(() => UnityEngine.Random.value);
        private readonly Held[] _held = new Held[Enum.GetValues(typeof(CuEffort)).Length];
        private int _level;
        private float _speakAt = -1f;
        private bool _passing;
        private bool _failed;

        internal CuUnwilling(CuConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
        }

        /// <summary>Runs every frame and presses the keys whose wait is over.</summary>
        /// <param name="able">False drops them: unconscious, on the ground, dying.</param>
        /// <param name="tier">The tier of the low mood effect right now.</param>
        internal void Tick(Player player, bool able, int tier)
        {
            _level = able && !_failed ? Math.Max(0, tier - FirstTier + 1) : 0;
            if (!able)
            {
                Drop();
                return;
            }

            try
            {
                if (_speakAt >= 0f && Time.time >= _speakAt)
                {
                    _speakAt = -1f;
                    CuBodyActs.Say(EPhraseTrigger.Negative);
                }

                for (int i = 0; i < _held.Length; i++)
                {
                    if (!_held[i].Waiting || Time.time < _held[i].At)
                    {
                        continue;
                    }

                    _held[i].Waiting = false;
                    if (!CuBrainFits.InMenu(player))
                    {
                        PressThrough(player.GetComponent<GamePlayerOwner>(), _held[i].Command);
                    }
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Forgets every key that is still waiting.</summary>
        internal void Drop()
        {
            Array.Clear(_held, 0, _held.Length);
            _speakAt = -1f;
            _level = 0;
        }

        internal void Reset()
        {
            Drop();
            _mind.Reset();
        }

        /// <summary>Presses a key that the mood has no say in.</summary>
        internal void PressThrough(GamePlayerOwner owner, ECommand command)
        {
            if (owner == null)
            {
                return;
            }

            bool before = _passing;
            _passing = true;
            try
            {
                owner.TranslateCommand(command);
            }
            finally
            {
                _passing = before;
            }
        }

        /// <returns>True when the game must not see this key now.</returns>
        internal bool HoldsBack(Player player, ECommand command)
        {
            if (_level <= 0 || _passing || _failed)
            {
                return false;
            }

            try
            {
                if (!Reads(player, command, out CuEffort effort))
                {
                    return false;
                }

                // Pressing again does not make it faster. A different key of the same kind counts instead.
                int slot = (int)effort;
                if (_held[slot].Waiting)
                {
                    _held[slot].Command = command;
                    return true;
                }

                if (!_mind.Agrees(effort, _level, Time.time, _config.LowMoodDelays.Value, _config.LowMoodRefusals.Value, out float delay))
                {
                    Refuse();
                    return true;
                }

                if (delay <= 0f)
                {
                    return false;
                }

                _held[slot] = new Held
                {
                    Waiting = true,
                    Command = command,
                    At = Time.time + delay
                };
                return true;
            }
            catch (Exception exception)
            {
                Fail(exception);
                return false;
            }
        }

        /// <param name="wanted">True while a walking key is pressed.</param>
        /// <returns>True while the legs must stay where they are.</returns>
        internal bool HoldsLegs(bool wanted)
        {
            if (_failed)
            {
                return false;
            }

            bool walks = _mind.Walks(wanted, _level, Time.time, _config.LowMoodDelays.Value, _config.LowMoodRefusals.Value, out bool refused);
            if (refused)
            {
                Refuse();
            }

            return !walks;
        }

        /// <summary>Only what the game would do right now: no "No" to a key that does nothing.</summary>
        private static bool Reads(Player player, ECommand command, out CuEffort effort)
        {
            effort = CuEffort.Inventory;
            switch (command)
            {
                case ECommand.ToggleInventory:
                    return !CuBrainFits.InMenu(player);
                case ECommand.ReloadWeapon:
                case ECommand.QuickReloadWeapon:
                    effort = CuEffort.Reload;
                    return !CuBrainFits.InMenu(player) && !CuBrainFits.HandsBusy(player) && player.HandsController.TryCast<Player.FirearmController>() != null;
            }

            EBoundItem? key = QuickSlot(command);
            if (key == null || CuBrainFits.InMenu(player) || CuBrainFits.HandsBusy(player))
            {
                return false;
            }

            effort = CuEffort.Heal;
            Item item = player.Inventory?.FastAccess?.GetBoundItem(key.Value);
            return item != null && item.TryCast<Meds>() != null;
        }

        private static EBoundItem? QuickSlot(ECommand command)
        {
            return command switch
            {
                ECommand.SelectFastSlot4 => EBoundItem.Item4,
                ECommand.SelectFastSlot5 => EBoundItem.Item5,
                ECommand.SelectFastSlot6 => EBoundItem.Item6,
                ECommand.SelectFastSlot7 => EBoundItem.Item7,
                ECommand.SelectFastSlot8 => EBoundItem.Item8,
                ECommand.SelectFastSlot9 => EBoundItem.Item9,
                ECommand.SelectFastSlot0 => EBoundItem.Item10,
                _ => null
            };
        }

        private void Refuse()
        {
            _speakAt = Time.time + SpeechDelay;
        }

        private void Fail(Exception exception)
        {
            _failed = true;
            Drop();
            _log.LogError($"Casualties Unescaped: low mood could not hold back a key and is off for this session: {exception}");
        }
    }
}
