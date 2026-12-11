using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(PlayerContext))]
public class ParkourManager : MonoBehaviour
{
    public bool IsRootMotionWorks => rootMotionWorks;
    public bool PlayingClimbUpDownAnim => playingClimbUpDownAnim;

    [SerializeField] private KeyCode highProfileKey = KeyCode.LeftShift;
    [SerializeField] private KeyCode jumpKey = KeyCode.Space;
    [SerializeField] private KeyCode dropKey = KeyCode.E;
    [SerializeField] private Vector3 boxSize = new(1.5f, 2.0f, 2.0f);
    [SerializeField] private LayerMask obstacleLayerMask;
    [SerializeField] private Vector3 hangingOffset = new(0f, -2.2f, -0.3f);
    [SerializeField] private float handLength = 0.1f;
    [SerializeField] private float shoulderLength = 0.5f;
    [SerializeField] private float minDistanceToJumpLeftRightInHanging = 1.5f;
    [SerializeField] private float minDistanceToJumpUpDownInHanging = 1.5f;
    [SerializeField] private float transferRotationSpeed = 180f;
    [SerializeField] private float transferMovingSpeed = 2f;
    [SerializeField] private float shimmySpeed = 2f;
    private const float boxForwardDistance = 1.5f;
    private LayerMask nodeLayer;
    private const int maxNodesForScan = 15;
    private readonly Collider[] foundNodes = new Collider[maxNodesForScan];
    private int foundNodesCount = 0;
    private const float maxLedgeTransferDistance = 2.5f;

    private PlayerContext ctx;
    private CharacterController controller;
    private Animator animator;
    private ParkourAnimatorBridge animBridge;

    private ParkourNode currentNode = null;
    [SerializeField] private Vector3 currentAnchorPoint = Vector3.zero;

    private bool rootMotionWorks = false;
    private bool playingClimbUpDownAnim = false;
    private HandState currentHandState = HandState.Left;

    private Vector3 targetPosForLinearTransfering = Vector3.zero;
    private Quaternion targetRotForLinearTransfering = Quaternion.identity;
    private bool linearTransfer = false;

    private enum HandState
    {
        Left,
        Right
    }

    private struct ParkourEdgeCandidate
    {
        public ParkourEdge Edge;
        public float Score;

        public ParkourEdgeCandidate(ParkourEdge edge, float score)
        {
            Edge = edge;
            Score = score;
        }
    }

    public void RootMotionNotWorks()
    {
        rootMotionWorks = false;
    }

    private void Awake()
    {
        ctx = GetComponent<PlayerContext>();
        controller = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();
        animBridge = GetComponentInChildren<ParkourAnimatorBridge>();
        nodeLayer = LayerMask.GetMask(ParkourNode.LayerName);
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (Input.GetKeyDown(KeyCode.F1))
        {
            Debug.Break();
        }
#endif

        if (linearTransfer)
        {
            TransferLinear(targetPosForLinearTransfering, targetRotForLinearTransfering);
            return;
        }

        ScanDropDownShimmyLedge();
        ScanNextLedgeOnWall();
        ScanWallToLedges();
        Shimmy();
        DropFromHanging();
        TransferIfClimbing();
        TransferIfHangHopping();
    }

    private void ScanDropDownShimmyLedge()
    {
        if (ctx.State != PlayerState.Idle && ctx.State != PlayerState.Locomotion && ctx.State != PlayerState.Balancing)
        {
            return;
        }

        Vector3 halfExtent = new(controller.radius * 1.5f, 0.3f, controller.radius * 1.5f);
        Vector3 boxStart = transform.position + Vector3.up * halfExtent.y;

        foundNodesCount = Physics.OverlapBoxNonAlloc(boxStart, halfExtent, foundNodes, transform.rotation, nodeLayer);
        ParkourNode bestNode = null;
        float minimalDistance = float.MaxValue;

        for (int i = 0; i < foundNodesCount; i++)
        {
            if (foundNodes[i].TryGetComponent<ParkourNode>(out var node) && node.NodeType == ParkourNodeType.Ledge)
            {
                Vector3 dirToNode = node.transform.position - node.PointAtProject(transform.position);
                float distance = dirToNode.magnitude;
                dirToNode.Normalize();

                if (minimalDistance > distance)
                {
                    minimalDistance = distance;
                    bestNode = node;
                }
            }
        }

        if (bestNode == null)
        {
            return;
        }

        string nodeFullName = bestNode.name;
        Transform curParent = bestNode.transform.parent;
        while (curParent != null)
        {
            nodeFullName = $"{curParent.name}/{nodeFullName}";
            curParent = curParent.parent;
        }

        if (Input.GetKeyDown(dropKey))
        {
            DropIntoHanging(bestNode);
        }
    }

    private void ScanWallToLedges()
    {
        // Only when on floor

        if (ctx.State != PlayerState.Idle && ctx.State != PlayerState.Locomotion)
        {
            return;
        }

        float inputX = Input.GetAxisRaw("Horizontal");
        float inputY = Input.GetAxisRaw("Vertical");
        Vector3 inputVec = new Vector3(inputX, 0, inputY).normalized;

        Transform cameraTransform = Camera.main.transform;
        Vector3 cameraForward = cameraTransform.forward;
        Vector3 cameraRight = cameraTransform.right;
        cameraForward.y = 0;
        cameraRight.y = 0;
        cameraForward.Normalize();
        cameraRight.Normalize();

        Vector3 moveVec = (cameraRight * inputVec.x + cameraForward * inputVec.z).normalized;

        ParkourNode bestNode = FindBestEntryNode(transform.position, moveVec);
        if (bestNode == null)
        {
            return;
        }

        string nodeFullName = bestNode.name;
        Transform curParent = bestNode.transform.parent;
        while (curParent != null)
        {
            nodeFullName = $"{curParent.name}/{nodeFullName}";
            curParent = curParent.parent;
        }

        if (Input.GetKey(highProfileKey) && Input.GetKeyDown(jumpKey))
        {
            currentNode = bestNode;
            Vector3 offset = hangingOffset.x * -currentNode.GlobalNormal + hangingOffset.z * -currentNode.GlobalNormal;
            offset.y = hangingOffset.y;
            currentAnchorPoint = currentNode.PointAtProject(transform.position) + offset;
            targetPosForLinearTransfering = currentAnchorPoint;
            targetRotForLinearTransfering = Quaternion.LookRotation(-currentNode.GlobalNormal);
            linearTransfer = true;
            ctx.State = PlayerState.Hanging;
            PlayHangingAnim();
        }
    }

    private ParkourNode FindBestEntryNode(Vector3 playerPosition, Vector3 inputDirection)
    {
        if (inputDirection.sqrMagnitude < 0.01f)
        {
            inputDirection = transform.forward;
        }
        else
        {
            inputDirection.Normalize();
        }

        Vector3 boxCenter = playerPosition + 0.5f * boxForwardDistance * inputDirection + boxSize.y * Vector3.up;
        Quaternion boxRotation = Quaternion.LookRotation(inputDirection);
        Vector3 halfExtents = boxSize * 0.5f;

        foundNodesCount = Physics.OverlapBoxNonAlloc(boxCenter, halfExtents, foundNodes, boxRotation, nodeLayer);

        ParkourNode bestNode = null;
        float highestScore = -float.MaxValue;

        for (int i = 0; i < foundNodesCount; i++)
        {
            if (foundNodes[i].TryGetComponent<ParkourNode>(out var node))
            {
                Vector3 dirToNode = node.transform.position - playerPosition;
                float distance = dirToNode.magnitude;
                dirToNode.Normalize();

                Vector3 dirToNodeProjection = new Vector3(dirToNode.x, 0f, dirToNode.z).normalized;
                float inputScore = Vector3.Dot(inputDirection, dirToNodeProjection);

                if (inputScore < 0.3f)
                {
                    continue;
                }

                float finalScore = inputScore / (distance + 0.1f);

                if (finalScore > highestScore)
                {
                    highestScore = finalScore;
                    bestNode = node;
                }
            }
        }

        return bestNode;
    }

    private void ScanNextLedgeOnWall()
    {
        if (ctx.State != PlayerState.Hanging || animator.IsInTransition(0))
        {
            return;
        }

        float inputY = Input.GetAxisRaw("Vertical");
        float inputX = Input.GetAxisRaw("Horizontal");
        Vector3 moveVec = (currentNode.GlobalRight * inputX + currentNode.transform.up * inputY).normalized;

        if (moveVec.sqrMagnitude <= 0.001f)
        {
            return;
        }

        if (!TryFindNextNode(currentNode, moveVec, out var bestEdge))
        {
            if (Mathf.Approximately(inputY, 0))
            {
                if (currentNode.Length != 0)
                {
                    ctx.State = PlayerState.Shimmy;
                    return;
                }
            }
            else if (inputY > 0)
            {
                if (CanClimbUp(out var posToTransfer))
                {
                    ClimbUp(posToTransfer);
                }
            }

            PlayHangingAnim();
            return;
        }

        string nodeFullName = bestEdge.TargetNode.name;
        Transform curParent = bestEdge.TargetNode.transform.parent;
        while (curParent != null)
        {
            nodeFullName = $"{curParent.name}/{nodeFullName}";
            curParent = curParent.parent;
        }

        TransferToNextLedge(bestEdge.TargetNode);
    }

    private bool TryFindNextNode(ParkourNode currentNode, Vector3 moveVec, out ParkourEdge bestEdge)
    {
        ParkourEdge bestEdgeTmp = null;

        float bestScore = -float.MaxValue;

        foreach (var edge in currentNode.OutgoingEdges)
        {
            if (!edge.FromRange.IsInto(currentNode.Project(transform.position)))
            {
                continue;
            }

            Vector3 fromPos = currentNode.PointAt((edge.FromRange.From + edge.FromRange.To) / 2);
            Vector3 rawDir = edge.GetDirection(fromPos);
            Debug.DrawRay(fromPos, moveVec, Color.blue);
            float distance = rawDir.magnitude;
            rawDir.Normalize();

            Vector3 dir = rawDir - currentNode.GlobalNormal * Vector3.Dot(rawDir, currentNode.GlobalNormal);
            Debug.DrawRay(fromPos, dir, Color.magenta);
            dir.Normalize();

            float dot = Vector3.Dot(dir, moveVec);
            if (dot < 0.8f)
            {
                continue;
            }

            float score = dot + maxLedgeTransferDistance - distance;

            if (score > bestScore)
            {
                bestScore = score;
                bestEdgeTmp = edge;
            }
        }

        bestEdge = bestEdgeTmp;
        return bestEdgeTmp != null;
    }

    private bool CanClimbUp(out Vector3 posToTransfer)
    {
        posToTransfer = Vector3.zero;
        Vector3 rawLedgePointForArms = currentNode.PointAtProject(transform.position);
        Vector3 newPlayerPos = rawLedgePointForArms - currentNode.GlobalNormal * controller.radius;

        if (Physics.CheckBox(rawLedgePointForArms + (controller.height / 2 + 0.05f) * Vector3.up, new(controller.radius, controller.height / 2, controller.radius), transform.rotation, obstacleLayerMask))
        {
            return false;
        }

        posToTransfer = newPlayerPos;
        return true;
    }

    private void ClimbUp(Vector3 posToTransfer)
    {
        currentAnchorPoint = posToTransfer;
        Debug.DrawRay(currentAnchorPoint, Vector3.up, Color.red, 5);
        animBridge.SetCurrentAnchorPoint(currentAnchorPoint);
        ctx.State = PlayerState.Climbing;
        currentNode = null;
        if (animator != null)
        {
            animBridge.ResetHandIK();
            animBridge.ResetHandPositions();
            rootMotionWorks = true;
            animator.CrossFade("Climbing", 0.15f, 0, 0f);
            playingClimbUpDownAnim = false;
        }
    }

    private void Shimmy()
    {
        if (ctx.State != PlayerState.Shimmy)
        {
            return;
        }

        playingClimbUpDownAnim = false;
        float inputY = Input.GetAxisRaw("Vertical");
        float inputX = Input.GetAxisRaw("Horizontal");
        Vector3 moveVec = (currentNode.GlobalRight * inputX + currentNode.transform.up * inputY).normalized;

        if (moveVec.sqrMagnitude < 0.001f || !Mathf.Approximately(inputY, 0))
        {
            ctx.State = PlayerState.Hanging;
            return;
        }

        float project = currentNode.Project(transform.position);
        if (Mathf.Abs(currentNode.Project(currentNode.End) - project) <= 0.01f && Vector3.Dot(moveVec, currentNode.GlobalRight) > 0
            || Mathf.Abs(currentNode.Project(currentNode.Start) - project) <= 0.01f && Vector3.Dot(moveVec, currentNode.GlobalRight) < 0)
        {
            ctx.State = PlayerState.Hanging;
            return;
        }

        Vector3 offset = hangingOffset.x * -currentNode.GlobalNormal + hangingOffset.z * -currentNode.GlobalNormal;
        offset.y = hangingOffset.y;
        Vector3 move = Mathf.Sign(Vector3.Dot(moveVec, currentNode.GlobalRight)) * shimmySpeed * Time.deltaTime * currentNode.GlobalRight;
        Vector3 newPos = transform.position + move;
        float newPosProj = currentNode.Project(newPos);
        newPos = currentNode.PointAt(newPosProj) + offset;
        currentAnchorPoint = newPos;

        controller.enabled = false;
        transform.position = newPos;
        controller.enabled = true;
    }

    private void TransferToNextLedge(ParkourNode bestNode)
    {
        if (bestNode == null)
        {
            currentNode = null;
            return;
        }

        var (oldLeft, oldRight) = (Vector3.zero, Vector3.zero);
        float inputY = Input.GetAxisRaw("Vertical");
        float inputX = Input.GetAxisRaw("Horizontal");
        Vector2 inputVec = new(inputX, inputY);
        Vector3 moveVec = Vector3.zero;

        if (currentNode != null)
        {
            Vector3 oldOffset = hangingOffset.x * -currentNode.GlobalNormal + hangingOffset.z * -currentNode.GlobalNormal;
            oldOffset.y = hangingOffset.y;

            (oldLeft, oldRight) = CalculatePointForArms(currentAnchorPoint - oldOffset, bestNode);
            moveVec = (currentNode.GlobalRight * inputX + currentNode.transform.up * inputY).normalized;
        }

        Vector3 offset = hangingOffset.x * -bestNode.GlobalNormal + hangingOffset.z * -bestNode.GlobalNormal;
        offset.y = hangingOffset.y;
        currentAnchorPoint = bestNode.PointAtProject(transform.position) + offset;
        float distance = Vector3.Distance(transform.position, currentAnchorPoint);

        Vector3 toNextNode = currentAnchorPoint - transform.position;
        float dot = Vector3.Dot(toNextNode.normalized, transform.right);
        var (newLeft, newRight) = CalculatePointForArms(currentAnchorPoint - offset, bestNode);

        if (inputY < 0 || toNextNode.magnitude >= minDistanceToJumpLeftRightInHanging)
        {
            if (animator != null)
            {
                if (oldLeft != Vector3.zero && oldRight != Vector3.zero)
                {
                    animBridge.SetPositionsForHandsOld(oldLeft, oldRight);
                }
                animBridge.SetPositionsForHandsNext(newLeft, newRight);
                Vector3 toNextNodeDir = toNextNode.normalized;
                animator.SetFloat("HopX", Vector3.Dot(toNextNodeDir, currentNode.GlobalRight));
                animator.SetFloat("HopY", Vector3.Dot(toNextNodeDir, Vector3.up));
                animator.CrossFade("Braced Hang Hop", 0.1f, 0, 0f);
                currentNode = bestNode;
                ctx.State = PlayerState.BracedHangHop;
                rootMotionWorks = true;
            }
            return;
        }

        bool lastPlayingClimbUpDownAnim = playingClimbUpDownAnim;
        if (animator != null && ctx.State == PlayerState.Hanging && !rootMotionWorks && !playingClimbUpDownAnim && distance < minDistanceToJumpUpDownInHanging)
        {
            currentHandState = HandState.Left;
            playingClimbUpDownAnim = true;
        }
        else if (distance >= minDistanceToJumpUpDownInHanging)
        {
            PlayHangingAnim();
            Debug.Log($"Jumping to ledge up/down (distance = {distance}, minDistanceToJump = {minDistanceToJumpUpDownInHanging})");
            return;
        }

        if (playingClimbUpDownAnim && lastPlayingClimbUpDownAnim)
        {
            currentHandState = currentHandState switch
            {
                HandState.Left => HandState.Right,
                _ => HandState.Left
            };
        }

        currentNode = bestNode;
        ctx.State = PlayerState.Climbing;

        string climbClipName = currentHandState == HandState.Left ? "Climbing Up Wall Left Hand" : "Climbing Up Wall Right Hand";
        animator.CrossFade(climbClipName, 0.15f, 0, 0f);
        Debug.Log($"Cross fade to {climbClipName}");
        if (currentHandState == HandState.Left)
        {
            animBridge.SetLeftHandPositionNext(newLeft);
        }
        else
        {
            animBridge.SetRightHandPositionNext(newRight);
        }
        rootMotionWorks = true;
    }

    private void DropFromHanging()
    {
        if (ctx.State != PlayerState.Hanging)
        {
            return;
        }

        if (Input.GetKeyDown(dropKey))
        {
            ctx.State = PlayerState.Jumping;
        }
    }

    private void DropIntoHanging(ParkourNode targetNode)
    {
        // TODO: из-за мгновенной телепортации без анимации после перехода в Hanging вызывается DropFromHanging(),
        //       из-за которого игрок падает со стены
        currentNode = targetNode;
        ctx.State = PlayerState.Hanging;
        Vector3 offset = hangingOffset.x * -currentNode.GlobalNormal + hangingOffset.z * -currentNode.GlobalNormal;
        offset.y = hangingOffset.y;
        currentAnchorPoint = currentNode.PointAtProject(transform.position) + offset;
        targetPosForLinearTransfering = currentAnchorPoint;
        targetRotForLinearTransfering = Quaternion.LookRotation(-currentNode.GlobalNormal);
        linearTransfer = true;
        PlayHangingAnim();
    }

    private void TransferIfClimbing()
    {
        if (ctx.State != PlayerState.Climbing || currentNode == null || animator.IsInTransition(0))
        {
            return;
        }

        Quaternion targetRot = Quaternion.LookRotation(-currentNode.GlobalNormal);
        Vector3 targetPos = currentAnchorPoint;
        float distSqr = (transform.position - targetPos).sqrMagnitude;
        bool reachedTarget = distSqr <= 0.25f; // ~50cm
        var stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        bool animFinishedStep = stateInfo.normalizedTime >= 0.85f;

        if (animFinishedStep && reachedTarget)
        {
            targetPosForLinearTransfering = targetPos;
            targetRotForLinearTransfering = targetRot;
            linearTransfer = true;
            rootMotionWorks = false;

            ctx.State = PlayerState.Hanging;

            float inputX = Input.GetAxisRaw("Horizontal");
            float inputY = Input.GetAxisRaw("Vertical");
            Vector2 inputVec = new(inputX, inputY);

            if (inputVec.sqrMagnitude <= 0.001f)
            {
                PlayHangingAnim();
            }
            return;
        }

        if (!animator.IsInTransition(0)
            && (stateInfo.IsName("Climbing Up Wall Left Hand") || stateInfo.IsName("Climbing Up Wall Right Hand")))
        {
            MatchTargetWeightMask positionMask = new(Vector3.one, 1f);

            animator.MatchTarget(
                targetPos,
                targetRot,
                AvatarTarget.Root,
                positionMask,
                0.15f,
                0.85f
            );
        }
    }

    private void TransferIfHangHopping()
    {
        if (ctx.State != PlayerState.BracedHangHop || currentNode == null || animator.IsInTransition(0))
        {
            return;
        }

        Quaternion targetRot = Quaternion.LookRotation(-currentNode.GlobalNormal);
        Vector3 targetPos = currentAnchorPoint;
        float distSqr = (transform.position - targetPos).sqrMagnitude;
        bool reachedTarget = distSqr <= 0.25f; // ~50cm
        var stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        bool animFinishedStep = stateInfo.normalizedTime >= 0.5f && IsHangHopAnimationClip(stateInfo);

        Debug.Log($"TransferIfHangHopping: {distSqr} ({reachedTarget}), {animFinishedStep}, {rootMotionWorks}, {animator.IsInTransition(0)}, {IsHangHopAnimationClip(stateInfo)}");

        if (animFinishedStep && reachedTarget)
        {
            Debug.Log("teleportation");
            targetPosForLinearTransfering = targetPos;
            targetRotForLinearTransfering = targetRot;
            linearTransfer = true;
            rootMotionWorks = false;

            ctx.State = PlayerState.Hanging;
            PlayHangingAnim();
            return;
        }

        if (currentNode != null && rootMotionWorks && !animator.IsInTransition(0) && IsHangHopAnimationClip(stateInfo))
        {
            Debug.Log("match target for hang hop animations");
            MatchTargetWeightMask positionMask = new(Vector3.one, 1f);

            animator.MatchTarget(
                targetPos,
                targetRot,
                AvatarTarget.Root,
                positionMask,
                0.15f,
                0.85f
            );
        }
    }

    private bool IsHangHopAnimationClip(AnimatorStateInfo state)
    {
        return state.IsName("Braced Hang Hop");
    }

    private void TransferLinear(Vector3 targetPos, Quaternion targetRot)
    {
        if (transform.position == targetPos && transform.rotation == targetRot)
        {
            linearTransfer = false;
            return;
        }

        controller.enabled = false;
        transform.position = Vector3.MoveTowards(transform.position, targetPos, transferMovingSpeed * Time.deltaTime);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, transferRotationSpeed * Time.deltaTime);
        controller.enabled = true;
    }

    private (Vector3 left, Vector3 right) CalculatePointForArms(Vector3 currentLedgePointForArms, ParkourNode node)
    {
        float distance = handLength;
        if (node.Length != 0)
        {
            float rawDistance = node.Length / 2f;
            distance = Mathf.Clamp(rawDistance, 0, shoulderLength / 2f);
        }

        Vector3 left = currentLedgePointForArms - node.Right * distance;
        Vector3 right = currentLedgePointForArms + node.Right * distance;

        return (left, right);
    }

    private void PlayHangingAnim()
    {
        if (animator != null && currentNode != null)
        {
            Vector3 offset = hangingOffset.x * -currentNode.GlobalNormal + hangingOffset.z * -currentNode.GlobalNormal;
            offset.y = hangingOffset.y;
            var (left, right) = CalculatePointForArms(currentAnchorPoint - offset, currentNode);
            animBridge.SetPositionsForHands(left, right);
            animator.CrossFade("Hanging Idle", 0.15f, 0, 0f);
            playingClimbUpDownAnim = false;
        }
    }

    private AnimationClip GetAnimationClipByName(string clipName)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return null;
        }

        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip.name == clipName)
            {
                return clip;
            }
        }
        return null;
    }

    private void OnDrawGizmos()
    {
        float inputX = Input.GetAxisRaw("Horizontal");
        float inputY = Input.GetAxisRaw("Vertical");
        Vector3 inputVec = new Vector3(inputX, 0, inputY).normalized;

        Transform cameraTransform = Camera.main.transform;
        Vector3 cameraForward = cameraTransform.forward;
        Vector3 cameraRight = cameraTransform.right;
        cameraForward.y = 0;
        cameraRight.y = 0;
        cameraForward.Normalize();
        cameraRight.Normalize();

        Vector3 moveVec = (cameraRight * inputVec.x + cameraForward * inputVec.z).normalized;

        if (Application.isPlaying && (ctx.State == PlayerState.Idle || ctx.State == PlayerState.Locomotion))
        {
            Vector3 boxCenter = transform.position + 0.5f * boxForwardDistance * moveVec + boxSize.y * Vector3.up;
            Gizmos.color = new Color(0f, 1f, 0.5f, 0.3f);
            Gizmos.DrawWireCube(boxCenter, boxSize);

            Vector3 halfExtent = new(controller.radius * 1.5f, 0.3f, controller.radius * 1.5f);
            boxCenter = transform.position + Vector3.up * halfExtent.y;
            Gizmos.color = Color.rebeccaPurple;
            Gizmos.DrawWireCube(boxCenter, halfExtent * 2);
        }

        if (foundNodesCount != 0)
        {
            Gizmos.color = Color.red;
            for (int i = 0; i < foundNodesCount; ++i)
            {
                var t = foundNodes[i].transform;
                var startPos = t.position;
                var node = foundNodes[i].GetComponent<ParkourNode>();
                Gizmos.DrawWireSphere(startPos, 0.1f);
                Gizmos.DrawRay(startPos, t.TransformDirection(node.Normal));
            }
        }
    }
}