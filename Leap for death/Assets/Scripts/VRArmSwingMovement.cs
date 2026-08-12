using UnityEngine;
using UnityEngine.XR;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
public class VRArmSwingMovement : MonoBehaviour
{
    [Header("References")]
    public Transform cameraTransform;
    public Transform vhsShakeTarget;
    public Rigidbody bodyRigidbody;
    public CapsuleCollider bodyCollider;

    [Header("Hands")]
    public XRNode leftHandNode = XRNode.LeftHand;
    public XRNode rightHandNode = XRNode.RightHand;

    [Header("Movement")]
    public float swingDeadzone = 0.15f;
    public float swingToSpeed = 1.4f;
    public float maxRunSpeed = 4.5f;
    public float acceleration = 18f;
    public float airControl = 0.25f;
    public float stopDrag = 8f;
    public float swingSmoothing = 8f;
    public float maxHandSwingSpeed = 2.5f;
    public float hardMaxBodySpeed = 5.5f;

    [Header("Body Collision")]
    public float bodyRadius = 0.28f;
    public float standingHeight = 1.75f;
    public float minimumHeight = 0.85f;
    public float groundCheckDistance = 0.12f;
    public LayerMask groundLayers = ~0;

    [Header("Crouch And Slide")]
    public float crouchHeight = 1.2f;
    public float crouchSpeedMultiplier = 0.65f;
    public float slideStartSpeed = 3.5f;
    public float slideBoost = 0.8f;
    public float slideDrag = 1.2f;

    [Header("VHS Camera Shake")]
    public bool cameraVhsShake = true;
    public float vhsPositionAmount = 0.006f;
    public float vhsRotationAmount = 0.45f;
    public float vhsShakeSpeed = 11f;

    InputDevice leftHand;
    InputDevice rightHand;
    Vector3 lastLeftHandPosition;
    Vector3 lastRightHandPosition;
    bool hasLastLeftHandPosition;
    bool hasLastRightHandPosition;
    Vector3 lastVhsOffset;
    Quaternion lastVhsRotation = Quaternion.identity;
    bool wasSliding;
    bool isGrounded;
    float currentSwingSpeed;
    float smoothedSwingSpeed;

    void Awake()
    {
        if (bodyRigidbody == null)
            bodyRigidbody = GetComponent<Rigidbody>();

        if (bodyCollider == null)
            bodyCollider = GetComponent<CapsuleCollider>();

        bodyRigidbody.useGravity = true;
        bodyRigidbody.freezeRotation = true;
        bodyRigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        bodyRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        bodyCollider.radius = bodyRadius;
        bodyCollider.direction = 1;
    }

    void Update()
    {
        if (!leftHand.isValid)
            leftHand = InputDevices.GetDeviceAtXRNode(leftHandNode);

        if (!rightHand.isValid)
            rightHand = InputDevices.GetDeviceAtXRNode(rightHandNode);

        currentSwingSpeed = GetSwingSpeed();
        smoothedSwingSpeed = Mathf.Lerp(
            smoothedSwingSpeed,
            currentSwingSpeed,
            1f - Mathf.Exp(-swingSmoothing * Time.deltaTime)
        );

        UpdateColliderToCamera();
    }

    void FixedUpdate()
    {
        if (cameraTransform == null)
            return;

        isGrounded = CheckGrounded();

        Vector3 moveDirection = GetLookMoveDirection();
        float headHeight = GetHeadHeight();
        bool crouching = headHeight < crouchHeight;

        float targetSpeed = Mathf.Max(0f, smoothedSwingSpeed - swingDeadzone) * swingToSpeed;
        targetSpeed = Mathf.Clamp(targetSpeed, 0f, maxRunSpeed);

        if (crouching)
            targetSpeed *= crouchSpeedMultiplier;

        Vector3 velocity = bodyRigidbody.linearVelocity;
        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);
        bool sliding = crouching && isGrounded && horizontalVelocity.magnitude > slideStartSpeed;

        if (sliding && !wasSliding)
            bodyRigidbody.AddForce(moveDirection * slideBoost, ForceMode.VelocityChange);

        wasSliding = sliding;

        Vector3 desiredVelocity = moveDirection * targetSpeed;
        float control = isGrounded ? acceleration : acceleration * airControl;

        if (sliding)
            desiredVelocity = moveDirection * Mathf.Min(
                Mathf.Max(horizontalVelocity.magnitude, slideStartSpeed),
                hardMaxBodySpeed
            );

        Vector3 velocityChange = desiredVelocity - horizontalVelocity;
        velocityChange = Vector3.ClampMagnitude(velocityChange, control * Time.fixedDeltaTime);
        bodyRigidbody.AddForce(velocityChange, ForceMode.VelocityChange);

        if (isGrounded && targetSpeed < 0.1f)
        {
            float drag = sliding ? slideDrag : stopDrag;
            Vector3 slowedHorizontal = Vector3.Lerp(horizontalVelocity, Vector3.zero, drag * Time.fixedDeltaTime);
            bodyRigidbody.linearVelocity = slowedHorizontal + Vector3.up * bodyRigidbody.linearVelocity.y;
        }

        ClampBodySpeed();
    }

    void LateUpdate()
    {
        ApplyVhsCameraShake();
    }

    float GetSwingSpeed()
    {
        if (cameraTransform == null)
            return 0f;

        float leftSpeed = GetHandSwingSpeed(leftHand, ref lastLeftHandPosition, ref hasLastLeftHandPosition);
        float rightSpeed = GetHandSwingSpeed(rightHand, ref lastRightHandPosition, ref hasLastRightHandPosition);

        return (leftSpeed + rightSpeed) * 0.5f;
    }

    float GetHandSwingSpeed(InputDevice hand, ref Vector3 lastPosition, ref bool hasLastPosition)
    {
        if (!hand.isValid)
            return 0f;

        if (!hand.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 currentPosition))
            return 0f;

        if (!hasLastPosition)
        {
            lastPosition = currentPosition;
            hasLastPosition = true;
            return 0f;
        }

        Vector3 delta = currentPosition - lastPosition;
        lastPosition = currentPosition;

        float speed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        return Mathf.Clamp(speed, 0f, maxHandSwingSpeed);
    }

    Vector3 GetLookMoveDirection()
    {
        Vector3 direction = Quaternion.Euler(0f, cameraTransform.eulerAngles.y, 0f) * Vector3.forward;

        if (direction.sqrMagnitude < 0.001f)
            return transform.forward;

        return direction.normalized;
    }

    void ClampBodySpeed()
    {
        Vector3 velocity = bodyRigidbody.linearVelocity;
        Vector3 horizontalVelocity = Vector3.ProjectOnPlane(velocity, Vector3.up);

        if (horizontalVelocity.magnitude <= hardMaxBodySpeed)
            return;

        horizontalVelocity = horizontalVelocity.normalized * hardMaxBodySpeed;
        bodyRigidbody.linearVelocity = horizontalVelocity + Vector3.up * velocity.y;
    }

    void UpdateColliderToCamera()
    {
        if (cameraTransform == null)
            return;

        Vector3 localHead = transform.InverseTransformPoint(cameraTransform.position);
        float height = Mathf.Clamp(localHead.y, minimumHeight, standingHeight);

        bodyCollider.radius = bodyRadius;
        bodyCollider.height = height;
        bodyCollider.center = new Vector3(localHead.x, height * 0.5f, localHead.z);
    }

    bool CheckGrounded()
    {
        Vector3 center = transform.TransformPoint(bodyCollider.center);
        float castDistance = (bodyCollider.height * 0.5f) - bodyCollider.radius + groundCheckDistance;

        return Physics.SphereCast(
            center,
            bodyCollider.radius * 0.95f,
            Vector3.down,
            out _,
            castDistance,
            groundLayers,
            QueryTriggerInteraction.Ignore
        );
    }

    float GetHeadHeight()
    {
        if (cameraTransform == null)
            return standingHeight;

        return Mathf.Clamp(transform.InverseTransformPoint(cameraTransform.position).y, minimumHeight, standingHeight);
    }

    void ApplyVhsCameraShake()
    {
        if (!cameraVhsShake)
            return;

        Transform target = vhsShakeTarget != null ? vhsShakeTarget : cameraTransform;

        if (target == null)
            return;

        target.localPosition -= lastVhsOffset;
        target.localRotation = target.localRotation * Quaternion.Inverse(lastVhsRotation);

        float time = Time.time * vhsShakeSpeed;
        lastVhsOffset = new Vector3(
            Mathf.PerlinNoise(time, 0.13f) - 0.5f,
            Mathf.PerlinNoise(0.37f, time) - 0.5f,
            0f
        ) * vhsPositionAmount;

        lastVhsRotation = Quaternion.Euler(
            (Mathf.PerlinNoise(time, 1.7f) - 0.5f) * vhsRotationAmount,
            (Mathf.PerlinNoise(2.1f, time) - 0.5f) * vhsRotationAmount,
            (Mathf.PerlinNoise(time, time) - 0.5f) * vhsRotationAmount
        );

        target.localPosition += lastVhsOffset;
        target.localRotation = target.localRotation * lastVhsRotation;
    }
}
