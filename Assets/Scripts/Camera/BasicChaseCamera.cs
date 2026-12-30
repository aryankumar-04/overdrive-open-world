using UnityEngine;

namespace Overdrive.CameraSystem
{
    /// <summary>
    /// Simple smooth chase camera for Phase 1 testing.
    /// Phase 2 replaces/extends this with collision avoidance, reverse swing, dynamic FOV, and interior view.
    /// </summary>
    public class BasicChaseCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 localOffset = new Vector3(0f, 2.35f, -6.2f);
        [SerializeField] private Vector3 lookOffset = new Vector3(0f, 1.05f, 2.0f);
        [SerializeField] private float positionSmoothTime = 0.08f;
        [SerializeField] private float rotationLerpSpeed = 8f;
        [SerializeField] private float minHeightAboveGround = 0.8f;

        private Vector3 _velocity;

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            if (target != null)
            {
                transform.position = target.TransformPoint(localOffset);
                transform.LookAt(target.TransformPoint(lookOffset), Vector3.up);
            }
        }

        private void LateUpdate()
        {
            if (target == null) return;

            Vector3 flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            Quaternion flatRot = Quaternion.LookRotation(flatForward.normalized, Vector3.up);

            Vector3 desiredPos = target.position + flatRot * localOffset;
            if (desiredPos.y < target.position.y + minHeightAboveGround)
                desiredPos.y = target.position.y + minHeightAboveGround;

            transform.position = Vector3.SmoothDamp(transform.position, desiredPos, ref _velocity, positionSmoothTime);

            Vector3 lookPoint = target.position + flatRot * lookOffset;
            Quaternion desiredRot = Quaternion.LookRotation(lookPoint - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, 1f - Mathf.Exp(-rotationLerpSpeed * Time.deltaTime));
        }
    }
}
