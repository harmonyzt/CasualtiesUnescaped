using System;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Sits on each part of the limp body during a fall and reports what it hits, how hard and where, as
    /// Limb.OnCollisionEnter2D does in C:U. Only the speed straight into the surface counts.
    /// </summary>
    public sealed class CuImpact : MonoBehaviour
    {
        /// <summary>Part, metres per second. Set while a fall is going on.</summary>
        internal static Action<EBodyPart, float> Report;

        private static bool _logged;

        private void OnCollisionEnter(Collision collision)
        {
            Action<EBodyPart, float> report = Report;
            if (report == null)
            {
                return;
            }

            try
            {
                // The parts of one body also bump into each other.
                Rigidbody other = collision.rigidbody;
                if (collision.contactCount == 0 || (other != null && other.GetComponent<CuImpact>() != null))
                {
                    return;
                }

                ContactPoint contact = collision.GetContact(0);
                Collider own = contact.thisCollider;
                BodyPartCollider part = own == null ? null : own.GetComponent<BodyPartCollider>();
                if (part == null)
                {
                    part = GetComponentInChildren<BodyPartCollider>();
                }

                report(part == null ? PartByName(gameObject.name) : part.BodyPartType, Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal)));
            }
            catch (Exception exception)
            {
                if (!_logged)
                {
                    _logged = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: reading an impact failed: {exception}");
                }
            }
        }

        private static EBodyPart PartByName(string bone)
        {
            bool Has(string text) => bone.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
            bool left = Has("L_") || Has("Left") || Has("LThigh") || Has("LCalf") || Has("LUpper") || Has("LFore");
            if (Has("Head") || Has("Neck"))
            {
                return EBodyPart.Head;
            }

            if (Has("arm") || Has("Palm"))
            {
                return left ? EBodyPart.LeftArm : EBodyPart.RightArm;
            }

            if (Has("Thigh") || Has("Calf") || Has("Foot"))
            {
                return left ? EBodyPart.LeftLeg : EBodyPart.RightLeg;
            }

            return Has("Spine") || Has("Rib") ? EBodyPart.Chest : EBodyPart.Stomach;
        }
    }
}
