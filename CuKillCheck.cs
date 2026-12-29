using System;
using System.Reflection;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Who can stop the game's own Kill. SPT ships a console command, "god", whose Kill patch silently cancels
    /// every death of the player. It is a toggle, stays on until the game is closed and writes nothing to the log.
    /// </summary>
    internal static class CuKillCheck
    {
        private static bool _searched;
        private static FieldInfo _god;

        /// <summary>True while SPT's god mode is on. False when it is off or cannot be read.</summary>
        internal static bool GodMode
        {
            get
            {
                try
                {
                    if (!_searched)
                    {
                        _searched = true;
                        _god = FindGodMode();
                    }

                    return _god != null && (bool)_god.GetValue(null);
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        private static FieldInfo FindGodMode()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "SPTushonka.Debugging")
                {
                    continue;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types;
                }

                foreach (Type type in types)
                {
                    if (type != null && type.Name == "GodModeCommand")
                    {
                        FieldInfo field = type.GetField("Enabled", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                        return field != null && field.FieldType == typeof(bool) ? field : null;
                    }
                }
            }

            return null;
        }
    }
}
