using UnityEngine;

[RequireComponent(typeof(Animator))]
class ParkourAnimatorBridge : MonoBehaviour
{
    [SerializeField] private float ikChangingSpeed = 4f;

    private ParkourManager parkourManager;
    private CharacterController controller;
    private PlayerContext ctx;
    private Animator animator;

    private float leftHandIKWeight = 0f;
    private float rightHandIKWeight = 0f;
    private float leftHandTargetIKWeight = 0f;
    private float rightHandTargetIKWeight = 0f;

    private Vector3 leftHandTargetOld = Vector3.zero;
    private Vector3 rightHandTargetOld = Vector3.zero;
    private Vector3 leftHandTargetNext = Vector3.zero;
    private Vector3 rightHandTargetNext = Vector3.zero;
    private Vector3 leftHandTarget = Vector3.zero;
    private Vector3 rightHandTarget = Vector3.zero;

    private Vector3 currentAnchorPoint = Vector3.zero;

    public enum HandState
    {
        Left,
        Right
    }

    private HandState currentHandState = HandState.Left;
    public HandState CurrentHandState => currentHandState;

    private void Awake()
    {
        parkourManager = GetComponentInParent<ParkourManager>();
        controller = GetComponentInParent<CharacterController>();
        ctx = GetComponentInParent<PlayerContext>();
        animator = GetComponent<Animator>();
    }

    private void Update()
    {
        leftHandIKWeight = Mathf.MoveTowards(leftHandIKWeight, leftHandTargetIKWeight, ikChangingSpeed * Time.deltaTime);
        rightHandIKWeight = Mathf.MoveTowards(rightHandIKWeight, rightHandTargetIKWeight, ikChangingSpeed * Time.deltaTime);
    }

    public void SetLeftHandPositionOld(Vector3 pos)
    {
        leftHandTargetOld = pos;
    }

    public void SetRightHandPositionOld(Vector3 pos)
    {
        rightHandTargetOld = pos;
    }

    public void SetPositionsForHandsOld(Vector3 left, Vector3 right)
    {
        SetLeftHandPositionOld(left);
        SetRightHandPositionOld(right);
    }

    public void SetLeftHandPositionNext(Vector3 pos)
    {
        leftHandTargetNext = pos;
    }

    public void SetRightHandPositionNext(Vector3 pos)
    {
        rightHandTargetNext = pos;
    }

    public void SetPositionsForHandsNext(Vector3 left, Vector3 right)
    {
        SetLeftHandPositionNext(left);
        SetRightHandPositionNext(right);
    }

    public void SetLeftHandPosition(Vector3 pos)
    {
        leftHandTarget = pos;
    }

    public void SetRightHandPosition(Vector3 pos)
    {
        rightHandTarget = pos;
    }

    public void SetPositionsForHands(Vector3 left, Vector3 right)
    {
        SetLeftHandPosition(left);
        SetRightHandPosition(right);
    }

    public void SetLeftHandPositionFromOld()
    {
        leftHandTarget = leftHandTargetOld;
    }

    public void SetRightHandPositionFromOld()
    {
        rightHandTarget = rightHandTargetOld;
    }

    public void SetPositionsForHandsFromOld()
    {
        SetLeftHandPositionFromOld();
        SetRightHandPositionFromOld();
    }

    public void SetLeftHandPositionFromNext()
    {
        leftHandTarget = leftHandTargetNext;
    }

    public void SetRightHandPositionFromNext()
    {
        rightHandTarget = rightHandTargetNext;
    }

    public void SetPositionsForHandsFromNext()
    {
        SetLeftHandPositionFromNext();
        SetRightHandPositionFromNext();
    }

    public void SetHandIK(float left, float right)
    {
        leftHandTargetIKWeight = left;
        rightHandTargetIKWeight = right;
    }

    public void SetRealHandIK(float left, float right)
    {
        leftHandIKWeight = left;
        rightHandIKWeight = right;
    }

    public void ApplyLeftHandIK()
    {
        leftHandTargetIKWeight = 1f;
    }

    public void ApplyRightHandIK()
    {
        rightHandTargetIKWeight = 1f;
    }

    public void ApplyHandIK()
    {
        SetHandIK(1f, 1f);
    }

    public void SetCurrentAnchorPoint(Vector3 anchorPoint)
    {
        currentAnchorPoint = anchorPoint;
    }

    public void SetHandState(HandState state)
    {
        currentHandState = state;
    }

    public void ClimbUp()
    {
        controller.enabled = false;
        transform.parent.position = currentAnchorPoint;
        controller.enabled = true;
        ctx.State = PlayerState.Idle;
        RootMotionNotWorks();
        ResetCurrentAnchorPoint();
    }

    public void ResetCurrentAnchorPoint()
    {
        currentAnchorPoint = Vector3.zero;
    }

    public void ResetLeftHandIK()
    {
        leftHandTargetIKWeight = 0;
    }

    public void ResetRightHandIK()
    {
        rightHandTargetIKWeight = 0;
    }

    public void ResetHandIK()
    {
        ResetLeftHandIK();
        ResetRightHandIK();
    }

    public void ResetHandPositions()
    {
        leftHandTargetOld = Vector3.zero;
        rightHandTargetOld = Vector3.zero;
        leftHandTargetNext = Vector3.zero;
        rightHandTargetNext = Vector3.zero;
        leftHandTarget = Vector3.zero;
        rightHandTarget = Vector3.zero;
    }

    public void ResetAll()
    {
        ResetCurrentAnchorPoint();
        ResetHandIK();
        ResetHandPositions();
    }

    public void OnClimbAnimResetHandIK()
    {
        if (ctx.State == PlayerState.Hanging || !parkourManager.PlayingClimbUpDownAnim)
        {
            return;
        }

        ResetHandIK();
    }

    public void OnClimbAnimResetLeftHandIK()
    {
        if (ctx.State == PlayerState.Hanging || !parkourManager.PlayingClimbUpDownAnim)
        {
            return;
        }

        ResetLeftHandIK();
    }

    public void OnClimbAnimResetRightHandIK()
    {
        if (ctx.State == PlayerState.Hanging || !parkourManager.PlayingClimbUpDownAnim)
        {
            return;
        }

        ResetRightHandIK();
    }

    public void RootMotionNotWorks()
    {
        parkourManager.RootMotionNotWorks();
    }

    private void OnAnimatorIK(int layerIndex)
    {
        if (animator)
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, leftHandIKWeight);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, rightHandIKWeight);
            animator.SetIKPosition(AvatarIKGoal.LeftHand, leftHandTarget);
            animator.SetIKPosition(AvatarIKGoal.RightHand, rightHandTarget);
        }
    }

    private void OnAnimatorMove()
    {
        if (!parkourManager.IsRootMotionWorks)
        {
            return;
        }
        controller.enabled = false;
        transform.parent.position += animator.deltaPosition;
        controller.enabled = true;
    }
}