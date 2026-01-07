using System.Collections;
using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private InputManager input;
    [SerializeField] private PlayerAudioManager playerAudio;
    [SerializeField] private CameraManager cameraManager;
    [SerializeField] private Transform cameraTransform;

    [Header("Movement Settings")]
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float sprintSpeed = 8f;
    [SerializeField] private float crouchSpeed = 3f;
    [SerializeField] private float movementSmoothTime = 0.1f;
    [SerializeField] private float rotationSmoothTime = 0.1f;

    [Header("Jump & Gravity")]
    [SerializeField] private float jumpForce = 5f;
    [SerializeField] private float gravityMultiplier = 1f;
    [SerializeField] private Transform groundDetector;
    [SerializeField] private float detectorRadius = 0.2f;
    [SerializeField] private LayerMask groundLayer;

    [Header("Step Handling")]
    [SerializeField] private Vector3 upperStepOffset = new Vector3(0, 0.3f, 0);
    [SerializeField] private float stepCheckerDistance = 0.5f;
    [SerializeField] private float stepSmooth = 0.1f;

    [Header("Climbing")]
    [SerializeField] private Transform climbDetector;
    [SerializeField] private float climbCheckDistance = 0.5f;
    [SerializeField] private LayerMask climbableLayer;
    [SerializeField] private Vector3 climbOffset;
    [SerializeField] private float climbSpeed = 3f;

    [Header("Gliding")]
    [SerializeField] private float glideSpeed = 10f;
    [SerializeField] private float glideDropSpeed = 1f;
    [SerializeField] private Vector3 glideRotationSpeed;
    [SerializeField] private float minGlideRotationX;
    [SerializeField] private float maxGlideRotationX;

    [Header("Combat & Checkpoint")]
    [SerializeField] private float resetComboInterval = 1f;
    [SerializeField] private Transform hidDetector;
    [SerializeField] private float hitDetectorradius = 1f;
    [SerializeField] private LayerMask hitLayer;
    [SerializeField] private Transform resetCheckpointPosition;

    private Rigidbody rb;
    private PlayerStance playerStance;
    private Animator animator;
    private CapsuleCollider capsuleCollider;
    private Coroutine resetCombo;

    private Vector3 currentVelocity;
    private float rotationSmoothVelocity;
    private Vector3 glideRotation = Vector3.zero;
    
    private Vector2 currentInput;
    private float currentSpeed;
    private bool canJump;
    private bool isGrounded;
    private bool isPunching;
    private int combo;

    private float originalHeight;
    private Vector3 originalCenter;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        animator = GetComponent<Animator>();
        capsuleCollider = GetComponent<CapsuleCollider>();

        originalHeight = capsuleCollider.height;
        originalCenter = capsuleCollider.center;

        playerStance = PlayerStance.Stand;
        HideAndLockCursor();

        canJump = true;
    }

    private void OnEnable()
    {
        input.OnMoveInput += UpdateInput;
        input.OnSprintInput += Sprint;
        input.OnJumpInput += Jump;
        input.OnClimbInput += TryStartClimb;
        input.OnCancelClimb += CancelClimb;
        input.OnCrouchInput += Crouch;
        input.OnGlideInput += StartGlide;
        input.OnCancelGlide += CancelGlide;
        input.OnPunchInput += Punch;
        cameraManager.OnChangePrespective += ChangePrespective;
    }

    private void OnDestroy()
    {
        input.OnMoveInput -= UpdateInput;
        input.OnSprintInput -= Sprint;
        input.OnJumpInput -= Jump;
        input.OnClimbInput -= TryStartClimb;
        input.OnCancelClimb -= CancelClimb;
        input.OnCrouchInput -= Crouch;
        input.OnGlideInput -= StartGlide;
        input.OnCancelGlide -= CancelGlide;
        input.OnPunchInput -= Punch;
        cameraManager.OnChangePrespective -= ChangePrespective;
    }

    private void Update()
    {
        CheckIsGrounded();
        HandleAnimation();
        
        CalculateTargetSpeed();
    }

    private void FixedUpdate()
    {
        switch (playerStance)
        {
            case PlayerStance.Stand:
            case PlayerStance.Crouch:
                HandleGroundMovement();
                HandleStep();
                ApplyExtraGravity();
                break;
            case PlayerStance.Climb:
                HandleClimbMovement();
                break;
            case PlayerStance.Glide:
                HandleGlideMovement();
                break;
        }
    }

    private void HideAndLockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void UpdateInput(Vector2 axisDirection)
    {
        currentInput = axisDirection;
    }

    private void CalculateTargetSpeed()
    {
        if(playerStance == PlayerStance.Crouch) currentSpeed = crouchSpeed;
        else if(playerStance == PlayerStance.Climb) currentSpeed = climbSpeed;
        else if(playerStance == PlayerStance.Glide) currentSpeed = glideSpeed;
        else if(currentSpeed > walkSpeed && currentInput.magnitude < 0.1f) currentSpeed = walkSpeed; 
    }

    private void HandleGroundMovement()
    {
        if (isPunching) return;

        Vector3 targetMoveDir = Vector3.zero;

        if (currentInput.magnitude >= 0.1f)
        {
            float targetAngle = 0f;

            if (cameraManager.cameraState == CameraState.ThirdPerson)
            {
                float rotationAngle = Mathf.Atan2(currentInput.x, currentInput.y) * Mathf.Rad2Deg + cameraTransform.eulerAngles.y;
                float smoothAngle = Mathf.SmoothDampAngle(transform.eulerAngles.y, rotationAngle, ref rotationSmoothVelocity, rotationSmoothTime);
                transform.rotation = Quaternion.Euler(0f, smoothAngle, 0f);
                targetAngle = rotationAngle;
                targetMoveDir = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
            }
            else 
            {
                transform.rotation = Quaternion.Euler(0f, cameraTransform.eulerAngles.y, 0f);
                Vector3 verticalDirection = currentInput.y * transform.forward;
                Vector3 horizontalDirection = currentInput.x * transform.right;
                targetMoveDir = (verticalDirection + horizontalDirection).normalized;
            }
        }

        Vector3 targetVelocity = targetMoveDir * currentSpeed;
        
        Vector3 velocityChange = new Vector3(targetVelocity.x, rb.velocity.y, targetVelocity.z);
        
        rb.velocity = Vector3.SmoothDamp(rb.velocity, velocityChange, ref currentVelocity, movementSmoothTime);
    }

    private void HandleClimbMovement()
    {
        if (Physics.Raycast(climbDetector.position, transform.forward, out RaycastHit hit, climbCheckDistance + 0.2f, climbableLayer))
        {
            Vector3 climbDir = Vector3.zero;

            Vector3 horizontal = currentInput.x * transform.right;
            Vector3 vertical = currentInput.y * transform.up;
            climbDir = (horizontal + vertical).normalized;

            rb.velocity = climbDir * climbSpeed;
            Quaternion targetRotation = Quaternion.LookRotation(-hit.normal);
            
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.fixedDeltaTime * 10f);

            animator.SetFloat("ClimbVelocityX", currentInput.x);
            animator.SetFloat("ClimbVelocityY", currentInput.y);
        }
        else
        {
            CancelClimb();
        }
    }

    private void HandleGlideMovement()
    {
        glideRotation.x += glideRotationSpeed.x * currentInput.y * Time.fixedDeltaTime;
        glideRotation.x = Mathf.Clamp(glideRotation.x, minGlideRotationX, maxGlideRotationX);
        glideRotation.y += glideRotationSpeed.y * currentInput.x * Time.fixedDeltaTime;
        
        transform.rotation = Quaternion.Euler(glideRotation);

        Vector3 forwardForce = transform.forward * glideSpeed;
        Vector3 downForce = Vector3.down * glideDropSpeed;
        
        rb.velocity = forwardForce + downForce;
    }

    private void Sprint(bool isSprint)
    {
        if (playerStance == PlayerStance.Stand && !isCrouchingOrClimbing())
        {
            currentSpeed = isSprint ? sprintSpeed : walkSpeed;
        }
    }

    private void Jump()
    {
        if (!canJump)
        {
            return;
        }
        else if (isGrounded && !isPunching && playerStance == PlayerStance.Stand)
        {   
            canJump = false;
            rb.velocity = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
            rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            
            animator.ResetTrigger("Jump");
            animator.SetBool("IsGrounded", false);

            animator.SetTrigger("Jump");
        }
    }

    public void OnLanding()
    {
        canJump = true;
    }

    private void HandleStep()
    {
        if (!isGrounded || rb.velocity.y > 0.1f) return;

        bool isHitLowerStep = Physics.Raycast(groundDetector.position, transform.forward, stepCheckerDistance);
        bool isHitUpperStep = Physics.Raycast(groundDetector.position + upperStepOffset, transform.forward, stepCheckerDistance);

        if (isHitLowerStep && !isHitUpperStep)
        {
            rb.position += new Vector3(0, stepSmooth, 0);
        }
    }

    private void TryStartClimb()
    {
        if (Physics.Raycast(climbDetector.position, transform.forward, out RaycastHit hit, climbCheckDistance, climbableLayer))
        {
            if (playerStance != PlayerStance.Climb)
            {
                StartClimbLogic(hit);
            }
        }
    }

    private void StartClimbLogic(RaycastHit hit)
    {
        animator.SetBool("IsClimbing", true);
        capsuleCollider.center = Vector3.up * 1.3f;

        Vector3 climbablePoint = hit.collider.bounds.ClosestPoint(transform.position);
        transform.position = hit.point - (transform.forward * 0.2f);
        transform.rotation = Quaternion.LookRotation(-hit.normal);

        playerStance = PlayerStance.Climb;
        rb.useGravity = false;
        currentSpeed = climbSpeed;

        cameraManager.SetFPPClampedCamera(true, transform.rotation.eulerAngles);
        cameraManager.SetTPPFieldOfView(70f);
    }

    private void CancelClimb()
    {
        if (playerStance == PlayerStance.Climb)
        {
            animator.SetBool("IsClimbing", false);
            capsuleCollider.center = originalCenter;

            playerStance = PlayerStance.Stand;
            rb.useGravity = true;
            
            rb.AddForce(-transform.forward * 2f, ForceMode.Impulse);
            currentSpeed = walkSpeed;

            cameraManager.SetFPPClampedCamera(false, transform.rotation.eulerAngles);
            cameraManager.SetTPPFieldOfView(40f);
        }
    }

    private void Crouch()
    {
        if (playerStance == PlayerStance.Crouch)
        {
            Vector3 checkerUpPosition = transform.position + (transform.up * originalHeight);
            bool isHeadBlocked = Physics.Raycast(transform.position, Vector3.up, originalHeight, groundLayer);

            if (!isHeadBlocked)
            {
                playerStance = PlayerStance.Stand;
                animator.SetBool("IsCrouch", false);
                currentSpeed = walkSpeed;
                capsuleCollider.height = originalHeight;
                capsuleCollider.center = originalCenter;
            }
        }
        else if (playerStance == PlayerStance.Stand && isGrounded)
        {
            playerStance = PlayerStance.Crouch;
            animator.SetBool("IsCrouch", true);
            currentSpeed = crouchSpeed;
            capsuleCollider.height = originalHeight * 0.6f;
            capsuleCollider.center = originalCenter * 0.6f;
        }
    }

    private void StartGlide()
    {
        if (playerStance != PlayerStance.Glide && !isGrounded && playerStance != PlayerStance.Climb)
        {
            glideRotation = transform.rotation.eulerAngles;
            playerStance = PlayerStance.Glide;
            animator.SetBool("IsGliding", true);
            playerAudio.PlayGlideSfx();
            
            rb.useGravity = false;
            rb.velocity = Vector3.zero;

            cameraManager.SetFPPClampedCamera(true, transform.rotation.eulerAngles);
        }
    }

    private void CancelGlide()
    {
        if (playerStance == PlayerStance.Glide)
        {
            playerStance = PlayerStance.Stand;
            animator.SetBool("IsGliding", false);
            playerAudio.StopGlideSfx();
            
            rb.useGravity = true;

            cameraManager.SetFPPClampedCamera(false, transform.rotation.eulerAngles);
        }
    }

    private void ApplyExtraGravity()
    {
        if (!isGrounded && playerStance == PlayerStance.Stand)
        {
            rb.AddForce(Physics.gravity * (gravityMultiplier - 1) * rb.mass);
        }
    }

    private void CheckIsGrounded()
    {
        isGrounded = Physics.CheckSphere(groundDetector.position, detectorRadius, groundLayer);
        animator.SetBool("IsGrounded", isGrounded);

        if (isGrounded && playerStance == PlayerStance.Glide)
        {
            CancelGlide();
        }
    }

    private void HandleAnimation()
    {
        if(playerStance == PlayerStance.Stand || playerStance == PlayerStance.Crouch)
        {
            Vector3 flatVel = new Vector3(rb.velocity.x, 0, rb.velocity.z);
            float animSpeed = flatVel.magnitude; 
            animator.SetFloat("Velocity", animSpeed);
            
            Vector3 localVel = transform.InverseTransformDirection(rb.velocity);
            animator.SetFloat("VelocityX", localVel.x);
            animator.SetFloat("VelocityZ", localVel.z);
        }
    }

    private void Punch()
    {
        if (!isPunching && playerStance == PlayerStance.Stand && isGrounded)
        {
            isPunching = true;
            combo = (combo % 3) + 1;
            animator.SetInteger("Combo", combo);
            animator.SetTrigger("Punch");
            
            rb.velocity = Vector3.zero; 
        }
    }

    public void EndPunch()
    {
        isPunching = false;
        if (resetCombo != null) StopCoroutine(resetCombo);
        resetCombo = StartCoroutine(ResetComboRoutine());
    }

    private IEnumerator ResetComboRoutine()
    {
        yield return new WaitForSeconds(resetComboInterval);
        combo = 0;
        animator.SetInteger("Combo", 0);
    }
    
    public void CheckHit()
    {
        Collider[] hitObjects = Physics.OverlapSphere(hidDetector.position, hitDetectorradius, hitLayer);
        foreach (Collider obj in hitObjects)
        {
            if (obj != null) Destroy(obj.gameObject);
        }
    }

    private void ChangePrespective()
    {
        animator.SetTrigger("ChangePerspective");
    }
    
    private bool isCrouchingOrClimbing()
    {
        return playerStance == PlayerStance.Crouch || playerStance == PlayerStance.Climb;
    }

    public void ResetPositionToCheckPoint()
    {
        if (resetCheckpointPosition != null)
        {
            rb.velocity = Vector3.zero;
            transform.position = resetCheckpointPosition.position;
            transform.rotation = resetCheckpointPosition.rotation;
        }
    }
}