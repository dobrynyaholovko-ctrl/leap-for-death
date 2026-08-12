using UnityEngine;
using UnityEngine.XR;

[RequireComponent(typeof(Rigidbody))]
public class VRHand : MonoBehaviour
{
    public XRNode handNode = XRNode.LeftHand;
    public Rigidbody handRigidbody;
    public SphereCollider handCollider;
    public Animator handAnimator;
    public Vector3 positionOffset;
    public Vector3 rotationOffset;
    public float smoothing = 24f;
    public float rotationSmoothing = 20f;
    public float maxVelocity = 18f;
    public float maxAngularVelocity = 25f;
    public bool vhsWobble = false;
    public float vhsWobbleAmount = 0.003f;
    public float vhsWobbleSpeed = 9f;

    InputDevice device;
    Vector3 targetLocalPosition;
    Quaternion targetLocalRotation = Quaternion.identity;
    bool hasTracking;

    void Awake()
    {
        if (handRigidbody == null)
            handRigidbody = GetComponent<Rigidbody>();

        if (handCollider == null)
            handCollider = GetComponent<SphereCollider>();

        handRigidbody.useGravity = false;
        handRigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        handRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        handRigidbody.maxAngularVelocity = maxAngularVelocity;
    }

    void Update()
    {
        if (!device.isValid)
            device = InputDevices.GetDeviceAtXRNode(handNode);

        bool hasPosition = device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position);
        bool hasRotation = device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation);

        hasTracking = hasPosition && hasRotation;

        if (hasPosition)
            targetLocalPosition = position + positionOffset;

        if (hasRotation)
            targetLocalRotation = rotation * Quaternion.Euler(rotationOffset);

        if (handAnimator == null)
            return;

        if (device.TryGetFeatureValue(CommonUsages.grip, out float grip))
            handAnimator.SetFloat("Grip", grip);

        if (device.TryGetFeatureValue(CommonUsages.trigger, out float trigger))
            handAnimator.SetFloat("Trigger", trigger);
    }

    void FixedUpdate()
    {
        if (!hasTracking)
            return;

        Vector3 targetPosition = transform.parent != null
            ? transform.parent.TransformPoint(targetLocalPosition)
            : targetLocalPosition;

        Quaternion targetRotation = transform.parent != null
            ? transform.parent.rotation * targetLocalRotation
            : targetLocalRotation;

        if (vhsWobble)
            targetPosition += GetVhsWobble();

        Vector3 velocity = (targetPosition - handRigidbody.position) * smoothing;
        handRigidbody.linearVelocity = Vector3.ClampMagnitude(velocity, maxVelocity);

        Quaternion difference = targetRotation * Quaternion.Inverse(handRigidbody.rotation);
        difference.ToAngleAxis(out float angle, out Vector3 axis);

        if (angle > 180f)
            angle -= 360f;

        if (axis.sqrMagnitude > 0.001f)
            handRigidbody.angularVelocity = Vector3.ClampMagnitude(
                axis.normalized * angle * Mathf.Deg2Rad * rotationSmoothing,
                maxAngularVelocity
            );
    }

    Vector3 GetVhsWobble()
    {
        float time = Time.time * vhsWobbleSpeed;

        return new Vector3(
            Mathf.PerlinNoise(time, 0.1f) - 0.5f,
            Mathf.PerlinNoise(0.2f, time) - 0.5f,
            Mathf.PerlinNoise(time, time) - 0.5f
        ) * vhsWobbleAmount;
    }
}
