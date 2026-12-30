#nullable enable
using System;
using UnityEngine;

namespace UniQRScanner {
    public sealed class OneEuroFilter : IJitterFilter {
        readonly Func<Vector3>? m_viewForward;

        public OneEuroFilter(Func<Vector3>? viewForward = null) {
            m_viewForward = viewForward;
        }

        Pose m_previous;
        Pose m_pose;
        Vector2 m_size;
        Vector3 m_velocity;
        Vector3 m_spin;
        double m_time = double.NegativeInfinity;

        public void Reset() => m_time = double.NegativeInfinity;

        static float Weight(float hz, float dt) => 1f - Mathf.Exp(-2f * Mathf.PI * hz * dt);

        public void Apply(Pose raw, Vector2 size, double time, out Pose pose, out Vector2 extent) {
            float dt = (float)(time - m_time);
            m_time = time;
            if (dt <= 0 || dt >= .35f) {
                m_velocity = m_spin = Vector3.zero;
                pose = m_previous = m_pose = raw;
                extent = m_size = size;
                return;
            }

            float velocityWeight = Weight(1.5f, dt);
            float rate = 1f / Mathf.Max(dt, 1f / 240f);
            m_velocity = Vector3.Lerp(m_velocity, (raw.position - m_previous.position) * rate, velocityWeight);
            var delta = raw.rotation * Quaternion.Inverse(m_previous.rotation);
            var spin = new Vector3(delta.x, delta.y, delta.z) * ((delta.w < 0 ? -2f : 2f) * rate);
            m_spin = Vector3.Lerp(m_spin, spin, velocityWeight);
            m_previous = raw;

            var forward = m_viewForward?.Invoke().normalized ?? raw.rotation * Vector3.forward;
            var error = raw.position - m_pose.position;
            var depth = forward * Vector3.Dot(error, forward);
            float axial = Vector3.Dot(m_velocity, forward);
            float lateral = (m_velocity - axial * forward).magnitude;
            m_pose.position += (error - depth) * Weight(1.8f + 22f * Mathf.Max(0, lateral - .025f), dt)
                + depth * Weight(.95f + 16f * Mathf.Max(0, Mathf.Abs(axial) - .04f), dt);
            m_pose.position = raw.position + Vector3.ClampMagnitude(m_pose.position - raw.position, .02f);

            var axis = raw.rotation * Vector3.forward;
            float roll = Vector3.Dot(m_spin, axis);
            float tilt = (m_spin - roll * axis).magnitude;
            float tiltWeight = Weight(.8f + 2.5f * Mathf.Max(0, tilt - .45f), dt);
            float rollWeight = Weight(1.7f + 3f * Mathf.Max(0, Mathf.Abs(roll) - .15f), dt);
            var swing = Quaternion.FromToRotation(m_pose.rotation * Vector3.forward, axis);
            var twist = Quaternion.Inverse(swing * m_pose.rotation) * raw.rotation;
            var rotation = Quaternion.Slerp(Quaternion.identity, swing, tiltWeight) * m_pose.rotation
                * Quaternion.Slerp(Quaternion.identity, twist, rollWeight);
            m_pose.rotation = Quaternion.RotateTowards(raw.rotation, rotation.normalized, 8f);
            m_size = Vector2.Lerp(m_size, size, Weight(1.2f, dt));
            pose = m_pose;
            extent = m_size;
        }
    }
}
