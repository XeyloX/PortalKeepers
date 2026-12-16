using System;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

// Editor-only virtual-device tests. Never emits operating-system input.
[InitializeOnLoad]
internal static class UnityTutorInputProbe
{
    internal static bool GameFocused => UnityTutorPing.IsUnityForeground() &&
        EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "GameView";
    private static UnityTutorTools.Command focusRequest;
    private static double focusDeadline;
    static UnityTutorInputProbe()
    {
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        EditorApplication.quitting += Cancel;
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.ExitingPlayMode) Cancel();
        };
    }
    internal static void WaitForFocus(UnityTutorTools.Command c)
    {
        if (!c.approved)
        {
            UnityTutorTools.Reply(c, UnityTutorTools.State(c, "NEEDS_APPROVAL",
                "Ask the user to permit the focus-required test and focus the requested Unity window."));
            return;
        }
        if (focusRequest != null) throw new InvalidOperationException("A focus wait is already active");
        if (c.kind != "game" && c.kind != "editor") throw new ArgumentException("Focus kind must be game or editor");
        focusRequest = c;
        focusDeadline = EditorApplication.timeSinceStartup + 10;
        UnityTutorTools.Reply(c, UnityTutorTools.State(c, "WAIT_FOCUS", "Waiting up to 10 seconds"));
    }
    private static void Tick()
    {
        if (focusRequest != null)
        {
            bool ready = focusRequest.kind == "game" ? GameFocused : UnityTutorPing.IsUnityForeground();
            bool expired = EditorApplication.timeSinceStartup >= focusDeadline;
            if (ready || expired)
            {
                var request = focusRequest; focusRequest = null;
                UnityTutorTools.Reply(request, UnityTutorTools.State(request,
                    ready ? "OK" : "FOCUS_TIMEOUT", ready ? "Focus verified now; recheck before input/capture" : "No test ran"));
            }
        }
#if ENABLE_INPUT_SYSTEM
        if (probe != null)
        {
            if (EditorApplication.timeSinceStartup > probe.deadline)
                Finish("INCONCLUSIVE", "Player loop did not complete within deadline");
            else if (!EditorApplication.isPlaying || EditorApplication.isPaused)
                Finish("CANCELLED", "Play session interrupted");
            else if (probe.completed)
                Finish(probe.checks.All(x=>x.passed) ? "OK" : "FAIL", "Movement probe complete");
            else if (probe.failure != null)
                Finish("INCONCLUSIVE", probe.failure);
        }
#endif
    }
    internal static void Cancel()
    {
        if (focusRequest != null)
        {
            var request = focusRequest; focusRequest = null;
            UnityTutorTools.Reply(request, UnityTutorTools.State(request, "CANCELLED"));
        }
#if ENABLE_INPUT_SYSTEM
        if (probe != null) Finish("CANCELLED", "Test interrupted");
#endif
    }
    internal static void Begin(UnityTutorTools.Command c)
    {
#if ENABLE_INPUT_SYSTEM
        if (probe != null) throw new InvalidOperationException("Test already running");
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || !c.approved)
            throw new InvalidOperationException("Requires an explicitly authorized, unpaused disposable Play session");
        if (c.kind != "keyboard-movement" && c.kind != "wall-collision" && c.kind != "camera-follow" && c.kind != "camera-relative" && c.kind != "player-rotation" && c.kind != "camera-orbit" && c.kind != "jump" && c.kind != "sprint" && c.kind != "interaction" && c.kind != "interaction-switch" && c.kind != "interaction-prompt") throw new ArgumentException("Unsupported test kind");
        if (float.IsNaN(c.expectedSpeed) || c.expectedSpeed < 1 || c.expectedSpeed > 10)
            throw new ArgumentException("Expected speed must be 1-10");
        var obj = UnityTutorTools.Resolve(c.target);
        var player = obj.GetComponent<PlayerInput>();
        if (player == null || !player.isActiveAndEnabled || PlayerInput.all.Count != 1 ||
            player.currentActionMap == null || player.currentActionMap.name != "Player")
            throw new InvalidOperationException("Requires exactly one active PlayerInput with Player map");
        var action = player.currentActionMap.FindAction("Move");
        if (action == null || !action.enabled || action.expectedControlType != "Vector2")
            throw new InvalidOperationException("Move must be an enabled Vector2 action");
        if (player.actions.FindControlSchemeIndex("Keyboard&Mouse") < 0)
            throw new InvalidOperationException("Keyboard&Mouse scheme missing");
        bool promptTest=c.kind=="interaction-prompt";
        bool switchTest=c.kind=="interaction-switch" || promptTest;
        GameObject interactionPrompt=null;
        bool interactionTest = c.kind == "interaction" || switchTest;
        Renderer switchRenderer=null;
        GameObject interactionTarget=null;
        if(interactionTest)
        {
            var input=player.currentActionMap.FindAction("Interact");
            var behaviour=obj.GetComponents<MonoBehaviour>().FirstOrDefault(b=>b!=null && b.isActiveAndEnabled && b.GetType().Name=="PlayerInteraction");
            var range=behaviour==null?null:new SerializedObject(behaviour).FindProperty("interactionRange");
            if(promptTest)
            {
                var prop=behaviour==null?null:new SerializedObject(behaviour).FindProperty("interactionPrompt");
                interactionPrompt=prop?.objectReferenceValue as GameObject;
                if(interactionPrompt==null || interactionPrompt!=UnityTutorTools.Resolve("Canvas/InteractionPrompt") ||
                    interactionPrompt.GetComponent<RectTransform>()==null)
                    throw new InvalidOperationException("Prompt reference or RectTransform missing");
            }
            interactionTarget=UnityTutorTools.Resolve("InteractionTarget");
            var collider=interactionTarget.GetComponent<BoxCollider>();
            if(input==null || !input.enabled || input.type!=InputActionType.Button || range==null ||
                range.propertyType!=SerializedPropertyType.Float || Mathf.Abs(range.floatValue-2f)>.001f ||
                collider==null || !collider.enabled || !interactionTarget.activeInHierarchy ||
                obj.GetComponent<CharacterController>()==null)
                throw new InvalidOperationException("Interaction probe requires Interact, PlayerInteraction range 2, and active InteractionTarget collider");
        }
        if(switchTest)
        {
            switchRenderer=interactionTarget.GetComponent<Renderer>();
            var switchBehaviour=interactionTarget.GetComponents<MonoBehaviour>().FirstOrDefault(b=>b!=null && b.isActiveAndEnabled &&
                b.GetType().GetInterfaces().Any(i=>i.Name=="IInteractable"));
            if(switchRenderer==null || !switchRenderer.enabled || switchBehaviour==null)
                throw new InvalidOperationException("Switch probe requires an enabled Renderer and IInteractable implementation");
        }
        bool sprintTest = c.kind == "sprint";
        if(sprintTest)
        {
            var sprint=player.currentActionMap.FindAction("Sprint");
            var movement=obj.GetComponents<MonoBehaviour>().FirstOrDefault(b=>b!=null && b.GetType().Name=="PlayerMovement");
            var so=movement==null?null:new SerializedObject(movement);
            var walk=so?.FindProperty("walkSpeed");var run=so?.FindProperty("sprintSpeed");
            if(sprint==null || !sprint.enabled || sprint.type!=InputActionType.Button ||
                walk==null || walk.propertyType!=SerializedPropertyType.Float || Mathf.Abs(walk.floatValue-3f)>.001f ||
                run==null || run.propertyType!=SerializedPropertyType.Float || Mathf.Abs(run.floatValue-6f)>.001f ||
                obj.GetComponent<CharacterController>()==null)
                throw new InvalidOperationException("Sprint probe requires enabled Sprint, CharacterController, walkSpeed 3 and sprintSpeed 6");
        }
        bool jumpTest = c.kind == "jump";
        float jumpHeight=0;
        if(jumpTest)
        {
            var jump=player.currentActionMap.FindAction("Jump");
            var movement=obj.GetComponents<MonoBehaviour>().FirstOrDefault(b=>b!=null && b.GetType().Name=="PlayerMovement");
            var height=movement==null?null:new SerializedObject(movement).FindProperty("jumpHeight");
            var cc=obj.GetComponent<CharacterController>();
            if(jump==null || !jump.enabled || jump.type!=InputActionType.Button || cc==null || !cc.enabled ||
                height==null || height.propertyType!=SerializedPropertyType.Float || !(height.floatValue>=.5f && height.floatValue<=3f))
                throw new InvalidOperationException("Jump probe requires enabled Jump, CharacterController and serialized height .5-3");
            jumpHeight=height.floatValue;
        }
        bool wallTest = c.kind == "wall-collision";
        bool cameraTest = c.kind == "camera-follow";
        Camera outputCamera = null;
        Behaviour brain = null, virtualCamera = null;
        bool relativeTest = c.kind == "camera-relative";
        bool rotationTest = c.kind == "player-rotation";
        bool orbitTest = c.kind == "camera-orbit";
        if (cameraTest || relativeTest || rotationTest || orbitTest)
        {
            outputCamera = Camera.main;
            brain = outputCamera == null ? null : outputCamera.GetComponents<Behaviour>().FirstOrDefault(b =>
                b != null && b.isActiveAndEnabled && b.GetType().FullName == "Unity.Cinemachine.CinemachineBrain");
            virtualCamera = UnityTutorTools.Resolve("PlayerCamera").GetComponents<Behaviour>().FirstOrDefault(b =>
                b != null && b.isActiveAndEnabled && b.GetType().FullName == "Unity.Cinemachine.CinemachineCamera");
            if (brain == null || virtualCamera == null ||
                outputCamera.gameObject.name != "Main Camera" ||
                brain.GetType().GetProperty("ActiveVirtualCamera") == null)
                throw new InvalidOperationException("Expected active Main Camera brain and PlayerCamera.");
        }
        float wallFront = 0;
        if (wallTest)
        {
            var controller = obj.GetComponent<CharacterController>();
            var wall = UnityTutorTools.Resolve("TestWall").GetComponent<BoxCollider>();
            if (controller == null || !controller.enabled || !controller.detectCollisions ||
                wall == null || !wall.enabled || wall.isTrigger ||
                new Vector2(obj.transform.position.x,obj.transform.position.z).magnitude > .02f ||
                Mathf.Abs(obj.transform.position.y - 1f) > controller.skinWidth + .03f ||
                Vector3.Distance(wall.bounds.center,new Vector3(0,1,5)) > .02f ||
                Vector3.Distance(wall.bounds.size,new Vector3(4,2,1)) > .02f)
                throw new InvalidOperationException("Wall test requires the Stage 1.4 starting geometry");
            wallFront = wall.bounds.min.z;
        }
        probe = new Probe { command = c, player = player, action = action, settings = InputSystem.settings,
            rotationTest = rotationTest, orbitTest = orbitTest, jumpTest=jumpTest, jumpHeight=jumpHeight, sprintTest=sprintTest, interactionTest=interactionTest, interactionTarget=interactionTarget, switchTest=switchTest, switchRenderer=switchRenderer, interactionPrompt=interactionPrompt, promptTest=promptTest,
            wallTest = wallTest, wallFront = wallFront,
            cameraTest = cameraTest, relativeTest = relativeTest, outputCamera = outputCamera, brain = brain, virtualCamera = virtualCamera,
            oldDevices = player.devices.ToArray(), oldScheme = player.currentControlScheme,
            oldAuto = player.neverAutoSwitchControlSchemes, oldRun = Application.runInBackground,
            deadline = EditorApplication.timeSinceStartup + 45 };
        try
        {
            // Clone rather than edit the persistent InputSettings asset.
            // InputManager destroys HideAndDontSave settings when replaced.
            // Retain original temporary settings before swapping.
            probe.originalFlags = probe.settings.hideFlags;
            if (probe.originalFlags == HideFlags.HideAndDontSave)
                probe.settings.hideFlags = HideFlags.DontSave;
            probe.temporary = UnityEngine.Object.Instantiate(probe.settings);
            probe.temporary.hideFlags = HideFlags.HideAndDontSave;
            probe.temporary.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            probe.temporary.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = probe.temporary;
            Application.runInBackground = true;
            player.neverAutoSwitchControlSchemes = true;
            probe.keyboard = InputSystem.AddDevice<Keyboard>();
            probe.mouse = InputSystem.AddDevice<Mouse>();
            player.SwitchCurrentControlScheme("Keyboard&Mouse", probe.keyboard, probe.mouse);
            if (orbitTest)
            {
                probe.orbital = virtualCamera.GetComponents<Behaviour>().FirstOrDefault(b=>b!=null && b.isActiveAndEnabled && b.GetType().FullName=="Unity.Cinemachine.CinemachineOrbitalFollow");
                if(probe.orbital==null) throw new InvalidOperationException("Orbital Follow missing");
                var controller = virtualCamera.GetComponents<Behaviour>().FirstOrDefault(b=>b!=null && b.isActiveAndEnabled && b.GetType().FullName=="Unity.Cinemachine.CinemachineInputAxisController");
                if(controller==null) throw new InvalidOperationException("Input Axis Controller missing");
                // Isolate the referenced Look asset from physical pointer devices during this disposable test.
                var entries = new SerializedObject(controller).FindProperty("m_ControllerManager.Controllers");
                var reference = entries.GetArrayElementAtIndex(0).FindPropertyRelative("Input.InputAction").objectReferenceValue as InputActionReference;
                if(reference==null || reference.action==null) throw new InvalidOperationException("Look reference missing");
                probe.lookAction=reference.action;
                probe.lookAsset=reference.action.actionMap.asset;
                probe.oldLookDevices=probe.lookAsset.devices;
                probe.lookAsset.devices=new InputDevice[]{probe.keyboard,probe.mouse};
                probe.lookRestricted=true;
            }
            if (rotationTest)
            {
                var movement = obj.GetComponents<MonoBehaviour>().FirstOrDefault(b => b != null && b.GetType().Name == "PlayerMovement");
                var speed = movement == null ? null : new SerializedObject(movement).FindProperty("rotationSpeed");
                if (speed == null || speed.propertyType != SerializedPropertyType.Float ||
                    !(speed.floatValue >= 90 && speed.floatValue <= 1440))
                    throw new InvalidOperationException("Rotation test requires serialized rotation speed between 90 and 1440 degrees/s");
                probe.rotationSpeed = speed.floatValue;
            }
            if (relativeTest)
            {
                var follow = virtualCamera.GetComponents<Behaviour>().FirstOrDefault(b => b != null &&
                    b.isActiveAndEnabled && b.GetType().FullName == "Unity.Cinemachine.CinemachineFollow");
                if (follow == null) throw new InvalidOperationException("Cinemachine Follow missing");
                var field = follow.GetType().GetField("FollowOffset");
                if (field == null || field.FieldType != typeof(Vector3))
                    throw new InvalidOperationException("Cinemachine FollowOffset unavailable");
                probe.follow = follow;
                probe.followOffset = field;
                probe.oldOffset = (Vector3)field.GetValue(follow);
                field.SetValue(follow, new Vector3(-7,4,0));
            }
            if(interactionTest)
            {
                probe.interactionOldPosition=interactionTarget.transform.position;
                probe.interactionOldRotation=obj.transform.rotation;
                probe.interactionPoseCaptured=true;
                if(switchTest)
                {
                    probe.nonInteractable=new GameObject("UnityTutor_NonInteractable");
                    probe.nonInteractable.AddComponent<BoxCollider>();
                    probe.nonInteractable.SetActive(false);
                }
                else Application.logMessageReceived+=InteractionLog;
            }
            // Keep the new interaction fixture from obstructing existing free-movement
            // measurements. Restore the collider even if a probe is interrupted.
            if(sprintTest || orbitTest)
            {
                var fixture=GameObject.Find("InteractionTarget");
                if(fixture!=null)
                {
                    probe.isolatedInteractionCollider=fixture.GetComponent<BoxCollider>();
                    if(probe.isolatedInteractionCollider!=null)
                    {
                        probe.isolatedInteractionColliderEnabled=probe.isolatedInteractionCollider.enabled;
                        probe.isolatedInteractionCollider.enabled=false;
                        Physics.SyncTransforms();
                    }
                }
            }
            InstallSampler();
            SetPhase();
            UnityTutorTools.Reply(c, UnityTutorTools.State(c, "RUNNING", "Virtual keyboard; no OS input"));
        }
        catch (Exception e) { Finish("INCONCLUSIVE", e.Message); }
#else
        UnityTutorTools.Reply(c, UnityTutorTools.State(c, "INCONCLUSIVE", "Input System disabled"));
#endif
    }
#if ENABLE_INPUT_SYSTEM
    private sealed class Probe
    {
        public UnityTutorTools.Command command;
        public PlayerInput player;
        public InputAction action;
        public InputSettings settings, temporary;
        public HideFlags originalFlags;
        public InputDevice[] oldDevices;
        public string oldScheme;
        public bool oldAuto, oldRun, sampling, sawBackground, sawForeground, phaseForeground;
        public Keyboard keyboard;
        public Mouse mouse;
        public int index, frame;
        public double deadline, phaseStart, gameStart;
        public Vector3 position;
        public bool completed;
        public bool wallTest, touchedWall, penetratedWall;
        public bool cameraTest;
        public bool rotationTest;
        public bool jumpTest, sprintTest, interactionTest, interactionPoseCaptured;
        public GameObject interactionTarget, nonInteractable;
        public bool switchTest, switchColorCaptured, switchColorMismatch;
        public Renderer switchRenderer;
        public GameObject interactionPrompt;
        public bool promptTest, promptMismatch;
        public Color switchOriginalColor;
        public BoxCollider isolatedInteractionCollider;
        public bool isolatedInteractionColliderEnabled;
        public Vector3 interactionOldPosition;
        public Quaternion interactionOldRotation;
        public int interactionLogs, interactionOtherLogs;
        public float jumpHeight, jumpBase, jumpPeak, jumpLastY, jumpMaxDt;
        public double jumpStart, jumpLanded;
        public int jumpPhase, jumpFrames;
        public bool jumpAirborne, jumpDescending, jumpRepress, jumpRepressInAir, jumpInputSeen, jumpUnexpectedRise;
        public Vector3 jumpOrigin;
        public bool orbitTest, lookRestricted;
        public Behaviour orbital;
        public InputAction lookAction;
        public InputActionAsset lookAsset;
        public UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>? oldLookDevices;
        public float orbitStartX, orbitStartY, orbitStartYaw, orbitMaxInput, orbitSumInput, orbitVerticalMouseDelta;
        public Vector2 orbitVerticalRange;
        public int orbitSamples;
        public Vector3 orbitStartPos, orbitStartCamera;
        public float rotationSpeed, rotationMaxError, rotationTravel, rotationStartError;
        public int rotationSteps;
        public Quaternion previousRotation;
        public Vector3 previousForward, previousRight;
        public bool relativeTest, relativeReady;
        public Behaviour follow;
        public System.Reflection.FieldInfo followOffset;
        public Vector3 oldOffset, expectedIntegral, lastPlayerPosition;
        public float maxStepError;
        public int relativeFrames;
        public Camera outputCamera;
        public Behaviour brain, virtualCamera;
        public Vector3 cameraStart, targetStart, cameraLast, cameraTargetStart;
        public float cameraMaxLag, cameraMaxMotion, cameraFirstLag;
        public bool cameraTracking, cameraMoved;
        public float wallFront, maxZ;
        public bool dropStarted, airborneObserved, downwardObserved, landedObserved;
        public float dropHeight, lowestY, lastY, settledMinY, settledMaxY;
        public double dropStartTime, landingTime;
        public int dropFrames;
        public string failure;
        public int observedFrames;
        public Vector2 lastInput;
        public bool lastKeyPressed;
        public List<UnityTutorTools.Check> checks = new List<UnityTutorTools.Check>();
    }
    private static Probe probe;
    internal static bool Busy => probe != null;
    private sealed class TutorFrameSampler {}
    private static PlayerLoopSystem RemoveSampler(PlayerLoopSystem loop)
    {
        if (loop.subSystemList != null)
            loop.subSystemList = loop.subSystemList.Where(s => s.type != typeof(TutorFrameSampler))
                .Select(RemoveSampler).ToArray();
        return loop;
    }
    private static bool InsertSampler(ref PlayerLoopSystem loop)
    {
        if (loop.type == typeof(UnityEngine.PlayerLoop.PreLateUpdate))
        {
            var children = (loop.subSystemList ?? Array.Empty<PlayerLoopSystem>()).ToList();
            children.Add(new PlayerLoopSystem { type = typeof(TutorFrameSampler), updateDelegate = SampleFrame });
            loop.subSystemList = children.ToArray();
            return true;
        }
        if (loop.subSystemList == null) return false;
        for (int i = 0; i < loop.subSystemList.Length; i++)
            if (InsertSampler(ref loop.subSystemList[i])) return true;
        return false;
    }
    private static void InstallSampler()
    {
        var loop = RemoveSampler(PlayerLoop.GetCurrentPlayerLoop());
        if (!InsertSampler(ref loop)) throw new InvalidOperationException("PreLateUpdate not found");
        PlayerLoop.SetPlayerLoop(loop);
    }
    private static void SampleFrame()
    {
        if (probe == null || probe.completed || probe.failure != null) return;
        try { ProbeTick(); }
        catch (Exception e) { probe.failure = e.Message; }
    }
    private static readonly string[] Names = { "Idle", "W", "A", "S", "D", "W+D", "Released" };
    private static readonly Key[][] Keys = { Array.Empty<Key>(), new[]{Key.W}, new[]{Key.A}, new[]{Key.S}, new[]{Key.D}, new[]{Key.W,Key.D}, Array.Empty<Key>() };
    private static readonly Vector2[] Directions = { Vector2.zero, Vector2.up, Vector2.left, Vector2.down, Vector2.right, new Vector2(1,1).normalized, Vector2.zero };
    private static readonly string[] WallNames = { "Approach wall", "Hold W against wall", "Move away", "Released" };
    private static readonly Key[][] WallKeys = { new[]{Key.W}, new[]{Key.W}, new[]{Key.S}, Array.Empty<Key>() };
    private static readonly Vector2[] WallDirections = { Vector2.up, Vector2.up, Vector2.down, Vector2.zero };
    private static readonly Key[][] CameraKeys = { Array.Empty<Key>(), new[]{Key.D}, Array.Empty<Key>() };
    private static readonly Vector2[] CameraDirections = { Vector2.zero, Vector2.right, Vector2.zero };
    private static readonly Key[][] RotationKeys = { Array.Empty<Key>(), new[]{Key.D}, new[]{Key.A}, new[]{Key.S}, new[]{Key.W}, new[]{Key.W,Key.D}, Array.Empty<Key>() };
    private static readonly Vector2[] RotationDirections = { Vector2.zero, Vector2.right, Vector2.left, Vector2.down, Vector2.up, new Vector2(1,1).normalized, Vector2.zero };
    private static readonly string[] RotationNames = {"Idle", "Turn right", "Reverse left", "Face backward", "Face forward", "Diagonal facing", "Release and hold facing"};
    private static readonly Key[][] SprintKeys = {Array.Empty<Key>(),new[]{Key.D},new[]{Key.D,Key.LeftShift},new[]{Key.D},new[]{Key.LeftShift},new[]{Key.A,Key.S,Key.LeftShift},Array.Empty<Key>()};
    private static readonly Vector2[] SprintDirections = {Vector2.zero,Vector2.right,Vector2.right,Vector2.right,Vector2.zero,new Vector2(-1,-1).normalized,Vector2.zero};
    private static readonly float[] SprintSpeeds = {0,3,6,3,0,6,0};
    private static readonly string[] SprintNames = {"Idle","Walk","Hold Shift to sprint","Release Shift while walking","Shift without movement","Diagonal sprint","Release all input"};
    private static void SetPhase()
    {
        probe.sampling = false;
        probe.phaseForeground = false;
        probe.phaseStart = EditorApplication.timeSinceStartup;
        probe.observedFrames = 0;
        probe.expectedIntegral = Vector3.zero;
        probe.maxStepError = 0;
        probe.relativeFrames = 0;
        probe.rotationMaxError=probe.rotationTravel=0;
        probe.rotationSteps=0;
        if(probe.interactionTest)
        {
            probe.interactionLogs=probe.interactionOtherLogs=0;
            probe.switchColorMismatch=false;
            probe.promptMismatch=false;
            var player=probe.player.transform;
            // All fixture changes are confined to an authorized disposable Play session.
            player.rotation=Quaternion.Euler(0,probe.index==5?270:90,0);
            probe.interactionTarget.transform.position=player.position+Vector3.right*((probe.index==3 || probe.index>=8)?4f:1.5f);
            if(probe.switchTest)
            {
                probe.nonInteractable.SetActive(probe.index>=8);
                probe.nonInteractable.transform.position=player.position+Vector3.right*1.5f;
            }
            Physics.SyncTransforms();
            InputSystem.QueueStateEvent(probe.keyboard,new KeyboardState(probe.index%2==1?new[]{Key.E}:Array.Empty<Key>()));
            return;
        }
        if(probe.sprintTest)
        {
            InputSystem.QueueStateEvent(probe.keyboard,new KeyboardState(SprintKeys[probe.index]));
            return;
        }
        if(probe.jumpTest)
        {
            InputSystem.QueueStateEvent(probe.keyboard,new KeyboardState());
            return;
        }
        if(probe.orbitTest)
        {
            probe.orbitSamples=0;
            probe.orbitMaxInput=probe.orbitSumInput=0;
            probe.orbitStartX=OrbitAxis(probe,"HorizontalAxis");
            probe.orbitStartY=OrbitAxis(probe,"VerticalAxis");
            var vertical=probe.orbital.GetType().GetField("VerticalAxis").GetValue(probe.orbital);
            probe.orbitVerticalRange=(Vector2)vertical.GetType().GetField("Range").GetValue(vertical);
            // The camera can start near either limit after prior tests or Fast Play.
            // Choose the direction with more travel, without modifying the camera.
            probe.orbitVerticalMouseDelta=probe.orbitVerticalRange.y-probe.orbitStartY >=
                probe.orbitStartY-probe.orbitVerticalRange.x ? -10f : 10f;
            probe.orbitStartPos=probe.player.transform.position;
            probe.orbitStartCamera=probe.outputCamera.transform.position;
            probe.orbitStartYaw=probe.outputCamera.transform.eulerAngles.y;
            InputSystem.QueueStateEvent(probe.keyboard,new KeyboardState(probe.index==3?new[]{Key.W}:Array.Empty<Key>()));
            return;
        }
        if(probe.rotationTest)
        {
            probe.previousRotation=probe.player.transform.rotation;
            probe.previousForward=Vector3.ProjectOnPlane(probe.outputCamera.transform.forward,Vector3.up).normalized;
            probe.previousRight=Vector3.ProjectOnPlane(probe.outputCamera.transform.right,Vector3.up).normalized;
            var direction=RotationDirections[probe.index];
            probe.rotationStartError=direction.sqrMagnitude>0 ? Quaternion.Angle(probe.previousRotation,
                Quaternion.LookRotation(probe.previousForward*direction.y+probe.previousRight*direction.x)) : 0;
        }
        InputSystem.QueueStateEvent(probe.keyboard, new KeyboardState((probe.rotationTest ? RotationKeys : probe.cameraTest ? CameraKeys : probe.wallTest ? WallKeys : Keys)[probe.index]));
    }
    private static void ProbeTick()
    {
        var p = probe;
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || p.player == null)
            throw new InvalidOperationException("Play session interrupted");
        var now = EditorApplication.timeSinceStartup;
        if (now > p.deadline) throw new TimeoutException("No sufficient game frames within test deadline");
        if (UnityTutorPing.IsUnityForeground()) { p.sawForeground = true; p.phaseForeground = true; }
        else p.sawBackground = true;
        if (!p.player.devices.Contains(p.keyboard) || !p.keyboard.enabled)
            throw new InvalidOperationException("Virtual keyboard is not paired and enabled");
        if (p.interactionTest) { InteractionTick(p); return; }
        if (p.sprintTest) { SprintTick(p); return; }
        if (p.jumpTest) { JumpTick(p); return; }
        if (p.cameraTest) { CameraTick(p); return; }
        if (p.orbitTest) { OrbitTick(p); return; }
        if (p.rotationTest) { RotationTick(p); return; }
        if (p.relativeTest) { RelativeTick(p); return; }
        if (p.wallTest && p.index == WallKeys.Length)
        {
            GravityTick(p);
            return;
        }
        var expected = (p.wallTest ? WallDirections : Directions)[p.index];
        var names = p.wallTest ? WallNames : Names;
        var keys = p.wallTest ? WallKeys : Keys;
        var actual = p.action.ReadValue<Vector2>();
        p.observedFrames++;
        p.lastInput = actual;
        p.lastKeyPressed = keys[p.index].All(k => p.keyboard[k].isPressed);
        if (p.wallTest)
        {
            var cc = p.player.GetComponent<CharacterController>();
            p.maxZ = Mathf.Max(p.maxZ,p.player.transform.position.z);
            p.penetratedWall |= p.player.transform.position.z > p.wallFront - cc.radius + cc.skinWidth + .05f;
            p.touchedWall |= (cc.collisionFlags & CollisionFlags.Sides) != 0;
        }
        if ((actual - expected).magnitude > .03f)
        {
            p.sampling = false;
            if (now - p.phaseStart > 3) throw new InvalidOperationException(names[p.index] + ": runtime input mismatch; expected " + expected + ", got " + actual +
                "; requested keys pressed=" + p.lastKeyPressed + "; game frames=" + p.observedFrames +
                "; position=" + p.player.transform.position.ToString("F3"));
            return;
        }
        if (!p.sampling)
        {
            p.sampling = true; p.position = p.player.transform.position;
            p.gameStart = Time.timeAsDouble; p.frame = Time.frameCount; return;
        }
        double dt = Time.timeAsDouble - p.gameStart;
        if (dt < (p.wallTest && p.index == 0 ? 2.2 : .45) || Time.frameCount - p.frame < 5) return;
        Vector3 velocity = (p.player.transform.position - p.position) / (float)dt;
        Vector3 desired = new Vector3(expected.x,0,expected.y) * p.command.expectedSpeed;
        bool ok = (velocity - desired).magnitude <= .2f && p.lastKeyPressed;
        string wallDetail = "";
        if (p.wallTest)
        {
            var horizontalVelocity = new Vector3(velocity.x,0,velocity.z);
            ok = (horizontalVelocity - desired).magnitude <= .2f && p.lastKeyPressed;
            if (p.index == 0)
                ok = p.lastKeyPressed && p.touchedWall && !p.penetratedWall &&
                    p.player.transform.position.z > p.wallFront - 1f;
            else if (p.index == 1)
            {
                desired = Vector3.zero;
                ok = p.lastKeyPressed && !p.penetratedWall && horizontalVelocity.magnitude <= .2f;
            }
            wallDetail = "; max Z=" + p.maxZ.ToString("F3") + "; side collision=" + p.touchedWall +
                "; penetrated=" + p.penetratedWall;
        }
        p.checks.Add(new UnityTutorTools.Check { label = names[p.index], passed = ok,
            detail = "Input " + actual.ToString("F3") + "; measured " + velocity.ToString("F3") +
                " units/game-second; expected " + desired.ToString("F3") + "; frames " + (Time.frameCount-p.frame) +
                "; foreground observed during phase=" + p.phaseForeground + "; runtime keys matched=" + p.lastKeyPressed + wallDetail });
        p.index++;
        if (p.index == keys.Length && !p.wallTest) p.completed = true;
        else if (p.index == keys.Length)
        {
            p.phaseForeground = false;
            InputSystem.QueueStateEvent(p.keyboard, new KeyboardState());
        }
        else SetPhase();
    }
    private static void InteractionLog(string message,string stack,LogType type)
    {
        var p=probe;
        if(p==null || !p.interactionTest || type!=LogType.Log)return;
        if(message=="InteractionTarget")p.interactionLogs++;
        else if(stack.Contains("PlayerInteraction:Update") || stack.Contains("PlayerInteraction.Update"))p.interactionOtherLogs++;
    }
    private static readonly string[] InteractionNames={"No input does not interact","Press and hold E logs one hit","Release does not interact","Out of range does not hit","Release before facing test","Facing away does not hit","Release before repeat","New press facing target hits again"};
    private static readonly string[] SwitchNames={"Idle retains original color","Press and hold E turns green","Release retains green","Out-of-range press retains green","Release before facing test","Facing-away press retains green","Release before toggle","Second valid press restores original","Release before plain collider","Plain collider safely ignored"};
    private static bool ColorMatches(Color a,Color b)=>Vector4.Distance((Vector4)a,(Vector4)b)<.02f;
    private static void InteractionTick(Probe p)
    {
        var input=p.player.currentActionMap.FindAction("Interact");
        bool pressed=p.index%2==1;
        if(input.IsPressed()!=pressed || !p.player.GetComponent<CharacterController>().isGrounded)
        {
            if(EditorApplication.timeSinceStartup-p.phaseStart>4)throw new InvalidOperationException("Interaction input/ground mismatch");
            return;
        }
        if(!p.sampling)
        {
            p.sampling=true;p.gameStart=Time.timeAsDouble;p.frame=Time.frameCount;
        }
        if(p.switchTest)
        {
            var color=p.switchRenderer.material.color;
            if(!p.switchColorCaptured)
            {
                p.switchOriginalColor=color;p.switchColorCaptured=true;
                if(ColorMatches(color,Color.green))throw new InvalidOperationException("Switch baseline must differ from green");
            }
            // Allow the input event to reach Update, then require the expected color
            // to remain stable for the remainder of the hold or release phase.
            if(Time.timeAsDouble-p.gameStart>.1 && !ColorMatches(color,p.index>=1 && p.index<=6?Color.green:p.switchOriginalColor))
                p.switchColorMismatch=true;
        }
        bool expectedPrompt=p.index!=3 && p.index!=5 && p.index<8;
        if(p.promptTest && Time.timeAsDouble-p.gameStart>.1 &&
            p.interactionPrompt.activeInHierarchy!=expectedPrompt) p.promptMismatch=true;
        if(Time.timeAsDouble-p.gameStart<.7 || Time.frameCount-p.frame<8)return;
        var t=p.player.transform;
        bool expectedHit=p.index!=3 && p.index!=5;
        bool hit=Physics.Raycast(t.position,t.forward,out RaycastHit info,2f);
        bool fixtureMatches=expectedHit?hit && info.collider.gameObject==p.interactionTarget:!hit;
        if(p.switchTest)
        {
            if(p.index>=8)fixtureMatches=hit && info.collider.gameObject==p.nonInteractable;
            var expectedColor=p.index>=1 && p.index<=6?Color.green:p.switchOriginalColor;
            var observed=p.switchRenderer.material.color;
            p.checks.Add(new UnityTutorTools.Check{label=SwitchNames[p.index],
                passed=fixtureMatches && !p.switchColorMismatch && ColorMatches(observed,expectedColor),
                detail=$"E held={pressed}; ray hit={(hit?info.collider.name:"none")}; color={observed}; expected={expectedColor}; stable={!p.switchColorMismatch}"});
            if(p.promptTest)
            {
                bool visible=p.interactionPrompt.activeInHierarchy;
                bool fits=true;
                string bounds="hidden";
                if(expectedPrompt && visible)
                {
                    Canvas.ForceUpdateCanvases();
                    var rect=p.interactionPrompt.GetComponent<RectTransform>();
                    var corners=new Vector3[4];rect.GetWorldCorners(corners);
                    var canvas=rect.GetComponentInParent<Canvas>();
                    Camera cam=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
                    var screen=corners.Select(c=>RectTransformUtility.WorldToScreenPoint(cam,c)).ToArray();
                    fits=screen.All(v=>v.x>=0 && v.x<=Screen.width && v.y>=0 && v.y<=Screen.height);
                    bounds=$"rect={screen[0]}..{screen[2]}; screen={Screen.width}x{Screen.height}";
                }
                p.checks.Add(new UnityTutorTools.Check{label=$"Prompt phase {p.index+1}: {(expectedPrompt?"visible":"hidden")}",
                    passed=fixtureMatches && !p.promptMismatch && visible==expectedPrompt && fits,
                    detail=$"active={visible}; expected={expectedPrompt}; stable={!p.promptMismatch}; within screen={fits}; {bounds}"});
            }
            if(++p.index==SwitchNames.Length)p.completed=true;else SetPhase();
            return;
        }
        int expectedLogs=p.index==1||p.index==7?1:0;
        p.checks.Add(new UnityTutorTools.Check{label=InteractionNames[p.index],
            passed=fixtureMatches && p.interactionLogs==expectedLogs && p.interactionOtherLogs==0,
            detail=$"E held={pressed}; ray hit={(hit?info.collider.name:"none")}; target logs={p.interactionLogs}; expected={expectedLogs}; other interaction logs={p.interactionOtherLogs}"});
        if(++p.index==InteractionNames.Length)p.completed=true;else SetPhase();
    }
    private static void SprintTick(Probe p)
    {
        var cc=p.player.GetComponent<CharacterController>();
        var sprint=p.player.currentActionMap.FindAction("Sprint");
        var actual=p.action.ReadValue<Vector2>();
        var expected=SprintDirections[p.index];
        bool held=SprintKeys[p.index].Contains(Key.LeftShift);
        var pos=p.player.transform.position;
        if((actual-expected).magnitude>.03f || sprint.IsPressed()!=held || !cc.isGrounded)
        {
            p.sampling=false;
            if(EditorApplication.timeSinceStartup-p.phaseStart>4)
                throw new InvalidOperationException(SprintNames[p.index]+": input or ground condition not reached");
            return;
        }
        if(!p.sampling)
        {
            p.sampling=true;p.position=pos;p.gameStart=Time.timeAsDouble;p.frame=Time.frameCount;
            return;
        }
        double elapsed=Time.timeAsDouble-p.gameStart;
        if(elapsed<.35 || Time.frameCount-p.frame<8)return;
        var velocity=Vector3.ProjectOnPlane(pos-p.position,Vector3.up)/(float)elapsed;
        float speed=velocity.magnitude;
        bool pass=Mathf.Abs(speed-SprintSpeeds[p.index])<.25f;
        p.checks.Add(new UnityTutorTools.Check{label=SprintNames[p.index],passed=pass,
            detail=$"Measured {speed:F3} m/s; expected {SprintSpeeds[p.index]:F1}; Sprint held={held}; Move={actual:F3}; frames={Time.frameCount-p.frame}"});
        if(++p.index==SprintKeys.Length)p.completed=true;else SetPhase();
    }
    // Observe actual post-Update movement with virtual keyboard input only.
    private static void JumpTick(Probe p)
    {
        var cc=p.player.GetComponent<CharacterController>();
        var jump=p.player.currentActionMap.FindAction("Jump");
        var pos=p.player.transform.position;
        double now=Time.timeAsDouble;
        void KeyState(bool pressed)=>InputSystem.QueueStateEvent(p.keyboard,new KeyboardState(pressed?new[]{Key.Space}:Array.Empty<Key>()));
        void Check(string label,bool pass,string detail)=>p.checks.Add(new UnityTutorTools.Check{label=label,passed=pass,detail=detail});
        if(p.jumpPhase==0)
        {
            if(!cc.isGrounded || jump.IsPressed()){p.jumpFrames=0;return;}
            if(++p.jumpFrames<10)return;
            p.jumpOrigin=pos;p.jumpBase=p.jumpLastY=pos.y;p.jumpPeak=pos.y;
            p.jumpStart=now;p.jumpPhase=1;KeyState(true);return;
        }
        double elapsed=now-p.jumpStart;
        if(p.jumpPhase==1)
        {
            p.jumpInputSeen|=jump.IsPressed();
            p.jumpAirborne|=!cc.isGrounded && pos.y-p.jumpBase>.1f;
            p.jumpMaxDt=Mathf.Max(p.jumpMaxDt,Time.deltaTime);
            p.jumpPeak=Mathf.Max(p.jumpPeak,pos.y);
            if(p.jumpAirborne && pos.y<p.jumpLastY-.005f)p.jumpDescending=true;
            if(p.jumpDescending && pos.y>p.jumpLastY+.03f && !cc.isGrounded)p.jumpUnexpectedRise=true;
            // Release during ascent, then press again in the air; hold through landing.
            if(p.jumpAirborne && elapsed>.18 && !p.jumpRepress){p.jumpRepress=true;KeyState(false);}
            else if(p.jumpRepress && !p.jumpRepressInAir && !jump.IsPressed() && !cc.isGrounded && elapsed>.28)
            {p.jumpRepressInAir=true;KeyState(true);}
            p.jumpLastY=pos.y;
            if(p.jumpAirborne && cc.isGrounded && elapsed>.45)
            {
                float height=p.jumpPeak-p.jumpBase;
                string detail=$"height={height:F3} m; target={p.jumpHeight:F3}; duration={elapsed:F3}s; max dt={p.jumpMaxDt:F3}s";
                Check("Space launches from ground",p.jumpInputSeen&&p.jumpAirborne,detail);
                Check("Jump reaches configured height",Mathf.Abs(height-p.jumpHeight)<=Mathf.Max(.18f,p.jumpHeight*.18f),detail);
                Check("Airborne press does not launch again",p.jumpRepressInAir&&p.jumpDescending&&!p.jumpUnexpectedRise,detail+"; airborne re-press="+p.jumpRepressInAir);
                Check("Returns to original ground",Mathf.Abs(pos.y-p.jumpBase)<.15f,detail+"; landing Y="+pos.y.ToString("F3"));
                p.jumpLanded=now;p.jumpPhase=2;return;
            }
            if(elapsed>5)throw new InvalidOperationException("Jump never completed; peak="+(p.jumpPeak-p.jumpBase).ToString("F3"));
            return;
        }
        if(p.jumpPhase==2)
        {
            if(!cc.isGrounded || pos.y-p.jumpBase>.15f || !jump.IsPressed())p.jumpUnexpectedRise=true;
            if(now-p.jumpLanded<.65)return;
            Check("Held Space does not repeat jump",!p.jumpUnexpectedRise&&cc.isGrounded,"Held through landing for .65 game seconds");
            Check("Idle jump preserves horizontal position",Vector3.ProjectOnPlane(pos-p.jumpOrigin,Vector3.up).magnitude<.1f,"Horizontal displacement="+Vector3.ProjectOnPlane(pos-p.jumpOrigin,Vector3.up).magnitude.ToString("F3"));
            KeyState(false);p.jumpPhase=3;return;
        }
        if(p.jumpPhase==3)
        {
            if(jump.IsPressed())return;
            p.jumpPhase=4;p.jumpStart=now;KeyState(true);return;
        }
        if(!cc.isGrounded && pos.y-p.jumpBase>.1f)
        {
            Check("New grounded press launches again",true,"Second takeoff after release");
            KeyState(false);p.completed=true;
        }
        else if(now-p.jumpStart>2)
        {
            Check("New grounded press launches again",false,"No second takeoff");
            KeyState(false);p.completed=true;
        }
    }
    private static float OrbitAxis(Probe p,string name)
    {
        var axis=p.orbital.GetType().GetField(name).GetValue(p.orbital);
        return (float)axis.GetType().GetField("Value").GetValue(axis);
    }
    private static void OrbitTick(Probe p)
    {
        if(!ReferenceEquals(p.brain.GetType().GetProperty("ActiveVirtualCamera").GetValue(p.brain),p.virtualCamera))
            throw new InvalidOperationException("PlayerCamera is not live");
        var delta=p.index==1?new Vector2(20,0):p.index==2?new Vector2(0,p.orbitVerticalMouseDelta):Vector2.zero;
        // Queue a delta for the following Input System update, rather than changing the orbit fields.
        if(p.orbitSamples<20 && delta!=Vector2.zero)
            InputSystem.QueueDeltaStateEvent(p.mouse.delta,delta);
        var look=p.lookAction.ReadValue<Vector2>();
        p.orbitMaxInput=Mathf.Max(p.orbitMaxInput,look.magnitude);
        p.orbitSumInput+=p.index==1?look.x:p.index==2?look.y:look.magnitude;
        p.orbitSamples++;
        if(!p.sampling){p.sampling=true;p.gameStart=Time.timeAsDouble;p.frame=Time.frameCount;}
        if(p.orbitSamples<30 || Time.timeAsDouble-p.gameStart<.75) return;
        float dx=Mathf.DeltaAngle(p.orbitStartX,OrbitAxis(p,"HorizontalAxis"));
        float dy=OrbitAxis(p,"VerticalAxis")-p.orbitStartY;
        var pos=p.player.transform.position;
        var movement=Vector3.ProjectOnPlane(pos-p.orbitStartPos,Vector3.up);
        var forward=Vector3.ProjectOnPlane(p.outputCamera.transform.forward,Vector3.up).normalized;
        var view=p.outputCamera.WorldToViewportPoint(pos);
        var distance=Vector3.Distance(pos,p.outputCamera.transform.position);
        bool framed=view.z>0 && Mathf.Abs(view.x-.5f)<.12f && Mathf.Abs(view.y-.5f)<.12f && Mathf.Abs(distance-8)<1;
        bool ok;
        string label;
        switch(p.index)
        {
            case 0: label="Idle orbit stable"; ok=Mathf.Abs(dx)<.1f && Mathf.Abs(dy)<.1f && movement.magnitude<.1f; break;
            case 1: label="Mouse X drives horizontal orbit"; ok=p.orbitMaxInput>10 && dx>40 && Mathf.Abs(dx-p.orbitSumInput*.2f)<3 && Mathf.Abs(dy)<.5f && Mathf.Abs(Mathf.DeltaAngle(p.orbitStartYaw,p.outputCamera.transform.eulerAngles.y))>35; break;
            case 2:
                label="Mouse Y drives vertical orbit";
                float expectedY=Mathf.Clamp(p.orbitStartY-p.orbitSumInput*.2f,p.orbitVerticalRange.x,p.orbitVerticalRange.y)-p.orbitStartY;
                ok=p.orbitMaxInput>5 && Mathf.Abs(expectedY)>15 && Mathf.Abs(dy)>15 &&
                    Mathf.Abs(dy-expectedY)<3 && Mathf.Abs(dx)<.5f;
                break;
            case 3: label="W follows orbited camera"; ok=movement.magnitude>1 && Vector3.Dot(movement.normalized,forward)>.95f && p.action.ReadValue<Vector2>().y>.95f && Vector3.Dot(p.player.transform.forward,forward)>.95f && Mathf.Abs(dx)<.1f && Mathf.Abs(dy)<.1f; break;
            default: label="Released mouse and movement stay idle"; ok=Mathf.Abs(dx)<.1f && Mathf.Abs(dy)<.1f && movement.magnitude<.15f && p.action.ReadValue<Vector2>().magnitude<.03f; break;
        }
        p.checks.Add(new UnityTutorTools.Check{label=label,passed=ok&&framed,detail="axis delta=("+dx.ToString("F2")+", "+dy.ToString("F2")+"); look peak="+p.orbitMaxInput.ToString("F2")+"; look sum="+p.orbitSumInput.ToString("F2")+"; movement="+movement.ToString("F3")+"; forward="+forward.ToString("F3")+"; radius="+distance.ToString("F2")+"; viewport="+view.ToString("F3")+"; frames="+p.orbitSamples});
        if(++p.index==5)p.completed=true;else SetPhase();
    }
    private static void RotationTick(Probe p)
    {
        if(p.outputCamera==null || p.brain==null || !ReferenceEquals(p.brain.GetType().GetProperty("ActiveVirtualCamera").GetValue(p.brain),p.virtualCamera))
            throw new InvalidOperationException("PlayerCamera is not live");
        var expected=RotationDirections[p.index];
        var actual=p.action.ReadValue<Vector2>();
        var rotation=p.player.transform.rotation;
        var direction=p.previousForward*expected.y+p.previousRight*expected.x;
        var desired=expected.sqrMagnitude>0 ? Quaternion.LookRotation(direction) : p.previousRotation;
        var before=p.previousRotation;
        p.previousRotation=rotation;
        p.previousForward=Vector3.ProjectOnPlane(p.outputCamera.transform.forward,Vector3.up).normalized;
        p.previousRight=Vector3.ProjectOnPlane(p.outputCamera.transform.right,Vector3.up).normalized;
        if((actual-expected).magnitude>.03f)
        {
            if(p.sampling || EditorApplication.timeSinceStartup-p.phaseStart>3)
                throw new InvalidOperationException("Rotation input mismatch: "+actual);
            return;
        }
        if(!p.sampling)
        {
            p.sampling=true;
            p.gameStart=Time.timeAsDouble-Time.deltaTime;
            p.frame=Time.frameCount;
            p.position=p.player.transform.position;
        }
        var predicted=Quaternion.RotateTowards(before,desired,p.rotationSpeed*Time.deltaTime);
        float step=Quaternion.Angle(before,rotation);
        p.rotationTravel+=step;
        p.rotationMaxError=Mathf.Max(p.rotationMaxError,Quaternion.Angle(predicted,rotation));
        if(step>.25f) p.rotationSteps++;
        double dt=Time.timeAsDouble-p.gameStart;
        // Allow enough game time to complete a 180 degree turn at the configured speed.
        if(dt<Mathf.Max(.55f,180f/p.rotationSpeed+.25f) || Time.frameCount-p.frame<8) return;
        var currentDirection=p.previousForward*expected.y+p.previousRight*expected.x;
        float alignment=expected.sqrMagnitude>0 ? Vector3.Angle(p.player.transform.forward,currentDirection) : 0;
        bool keysMatch=new[]{Key.W,Key.A,Key.S,Key.D}.All(k=>p.keyboard[k].isPressed==RotationKeys[p.index].Contains(k));
        bool moving=expected.sqrMagnitude>0;
        bool ok=keysMatch && p.rotationMaxError<1.5f && (moving
            ? alignment<3f && (p.rotationStartError<30 || p.rotationSteps>=2)
            : p.rotationTravel<.5f && Vector3.Distance(p.position,p.player.transform.position)<.1f);
        p.checks.Add(new UnityTutorTools.Check {label=RotationNames[p.index],passed=ok,
            detail="speed="+p.rotationSpeed.ToString("F1")+" deg/s; start error="+p.rotationStartError.ToString("F2")+
            "; final alignment="+alignment.ToString("F2")+"; total turn="+p.rotationTravel.ToString("F2")+
            "; turning frames="+p.rotationSteps+"; max per-frame prediction error="+p.rotationMaxError.ToString("F2")+
            "; foreground="+p.phaseForeground+"; keys matched="+keysMatch});
        if(++p.index==RotationKeys.Length) p.completed=true;
        else SetPhase();
    }
    private static void RelativeTick(Probe p)
    {
        if (p.outputCamera == null || p.brain == null || p.follow == null)
            throw new InvalidOperationException("Camera components lost");
        var active = p.brain.GetType().GetProperty("ActiveVirtualCamera").GetValue(p.brain);
        var pos = p.player.transform.position;
        var cam = p.outputCamera.transform;
        var forward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        var right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        var actual = p.action.ReadValue<Vector2>();
        var expected = Directions[p.index];
        bool live = ReferenceEquals(active,p.virtualCamera);
        if (!p.relativeReady)
        {
            if (!live || Vector3.Distance(cam.position-pos,new Vector3(-7,4,0)) > .05f ||
                Vector3.Dot(forward,Vector3.right)<.99f || actual.magnitude>.03f)
            {
                if (EditorApplication.timeSinceStartup-p.phaseStart>8)
                    throw new InvalidOperationException("Rotated camera failed to settle");
                return;
            }
            p.relativeReady=true;
            p.checks.Add(new UnityTutorTools.Check {label="90-degree camera setup",passed=true,
                detail="Live PlayerCamera; offset="+(cam.position-pos).ToString("F3")+"; forward="+forward.ToString("F3")});
        }
        if (!live || Vector3.Dot(forward,Vector3.right)<.95f)
            throw new InvalidOperationException("Rotated camera basis no longer valid");
        if ((actual-expected).magnitude>.03f)
        {
            p.sampling=false;
            p.expectedIntegral=Vector3.zero;
            p.relativeFrames=0;
            p.maxStepError=0;
            if (EditorApplication.timeSinceStartup-p.phaseStart>3)
                throw new InvalidOperationException("Relative input mismatch: "+actual);
            return;
        }
        var desired=(forward*expected.y+right*expected.x)*p.command.expectedSpeed;
        if (!p.sampling)
        {
            p.sampling=true; p.position=pos; p.lastPlayerPosition=pos;
            p.gameStart=Time.timeAsDouble; p.frame=Time.frameCount; return;
        }
        var step=Vector3.ProjectOnPlane(pos-p.lastPlayerPosition,Vector3.up);
        p.lastPlayerPosition=pos;
        var predicted=desired*Time.deltaTime;
        p.expectedIntegral+=predicted;
        p.maxStepError=Mathf.Max(p.maxStepError,(step-predicted).magnitude);
        p.relativeFrames++;
        double dt=Time.timeAsDouble-p.gameStart;
        if(dt<.45 || p.relativeFrames<8) return;
        var velocity=Vector3.ProjectOnPlane(pos-p.position,Vector3.up)/(float)dt;
        var reference=p.expectedIntegral/(float)dt;
        bool keysMatch=new[]{Key.W,Key.A,Key.S,Key.D}.All(k=>p.keyboard[k].isPressed==Keys[p.index].Contains(k));
        bool ok=keysMatch && (velocity-reference).magnitude<.2f &&
            Mathf.Abs(pos.y-p.position.y)<.12f && p.maxStepError<.08f;
        p.checks.Add(new UnityTutorTools.Check {label="Rotated "+Names[p.index],passed=ok,
            detail="input="+actual.ToString("F3")+"; velocity="+velocity.ToString("F3")+
            "; expected="+reference.ToString("F3")+"; max frame error="+p.maxStepError.ToString("F3")+
            "; frames="+p.relativeFrames+"; keys matched="+keysMatch+"; foreground="+p.phaseForeground});
        if(++p.index==Keys.Length) p.completed=true;
        else SetPhase();
    }
    private static void CameraTick(Probe p)
    {
        if (p.outputCamera == null || !p.outputCamera.isActiveAndEnabled || p.brain == null)
            throw new InvalidOperationException("Output camera unavailable");
        var actual = p.action.ReadValue<Vector2>();
        var expected = CameraDirections[p.index];
        if ((actual-expected).magnitude > .03f)
        {
            p.sampling = false;
            if (EditorApplication.timeSinceStartup - p.phaseStart > 3)
                throw new InvalidOperationException("Camera test input mismatch: " + actual);
            return;
        }
        var active = p.brain.GetType().GetProperty("ActiveVirtualCamera").GetValue(p.brain);
        bool live = ReferenceEquals(active, p.virtualCamera);
        var pos = p.player.transform.position;
        var cam = p.outputCamera.transform;
        var offset = new Vector3(0,4,-7);
        float error = Vector3.Distance(cam.position-pos,offset);
        var screen = p.outputCamera.WorldToViewportPoint(pos);
        bool centered = screen.z > 0 && Mathf.Abs(screen.x-.5f)<.08f && Mathf.Abs(screen.y-.5f)<.08f;
        if (!p.sampling)
        {
            p.sampling = true; p.gameStart = Time.timeAsDouble; p.frame = Time.frameCount;
            p.cameraStart = cam.position; p.targetStart = pos; p.cameraLast = cam.position;
            p.cameraMaxLag = 0; p.cameraMaxMotion = 0; p.cameraTracking = true; p.cameraMoved = false;
            p.cameraFirstLag = error;
            return;
        }
        p.cameraTracking &= live;
        p.cameraMaxLag = Mathf.Max(p.cameraMaxLag,error);
        p.cameraMaxMotion = Mathf.Max(p.cameraMaxMotion,Vector3.Distance(cam.position,p.cameraLast));
        p.cameraMoved |= Vector3.Distance(cam.position,p.cameraStart) > .1f;
        p.cameraLast = cam.position;
        double dt = Time.timeAsDouble-p.gameStart;
        if (dt < (p.index==1 ? 1.2 : 1.8) || Time.frameCount-p.frame<8) return;
        var playerDelta = pos-p.targetStart;
        var cameraDelta = cam.position-p.cameraStart;
        bool ok;
        string label;
        if (p.index == 0)
        {
            label = "Brain selects PlayerCamera; initial composition";
            ok = live && error < .12f && centered && playerDelta.magnitude < .1f;
        }
        else if (p.index == 1)
        {
            label = "Camera follows moving player with damping";
            ok = p.cameraTracking && playerDelta.x > 2.5f && Mathf.Abs(playerDelta.z)<.15f &&
                p.cameraMoved && cameraDelta.x > 1.5f && p.cameraMaxLag>.04f &&
                p.cameraMaxLag<2f && error<1.2f && screen.z>0 &&
                screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1;
        }
        else
        {
            label = "Released input: settles at offset and centers target";
            ok = p.cameraTracking && error<.12f && centered && playerDelta.magnitude<.15f;
        }
        p.checks.Add(new UnityTutorTools.Check { label = label, passed = ok,
            detail = "Active PlayerCamera="+live+"; player delta="+playerDelta.ToString("F3")+
                "; output camera delta="+cameraDelta.ToString("F3")+"; offset="+(cam.position-pos).ToString("F3")+
                "; offset error="+error.ToString("F3")+"; max lag="+p.cameraMaxLag.ToString("F3")+
                "; target viewport="+screen.ToString("F3")+"; frames="+(Time.frameCount-p.frame)+
                "; foreground observed during phase="+p.phaseForeground });
        if (++p.index == CameraKeys.Length) p.completed=true;
        else SetPhase();
    }
    private static void GravityTick(Probe p)
    {
        var cc = p.player.GetComponent<CharacterController>();
        if (cc == null || !cc.enabled) throw new InvalidOperationException("Controller lost during drop test");
        if (p.action.ReadValue<Vector2>().magnitude > .03f)
            throw new InvalidOperationException("Unexpected movement input during drop test");
        var t = p.player.transform;
        double now = Time.timeAsDouble;
        if (!p.dropStarted)
        {
            if (!cc.isGrounded) throw new InvalidOperationException("Player not grounded before drop");
            // Disposable Play session only: place the player above unobstructed ground.
            cc.enabled = false;
            t.position = new Vector3(0,3,0);
            cc.enabled = true;
            Physics.SyncTransforms();
            p.dropHeight = p.lastY = p.lowestY = t.position.y;
            p.dropStartTime = now;
            p.dropStarted = true;
            return;
        }
        float y = t.position.y;
        p.dropFrames++;
        p.lowestY = Mathf.Min(p.lowestY,y);
        p.airborneObserved |= !cc.isGrounded;
        p.downwardObserved |= y < p.lastY - .001f && !cc.isGrounded;
        p.lastY = y;
        if (!p.landedObserved && p.airborneObserved && cc.isGrounded &&
            (cc.collisionFlags & CollisionFlags.Below) != 0)
        {
            p.landedObserved = true;
            p.landingTime = now;
            p.settledMinY = p.settledMaxY = y;
        }
        if (p.landedObserved)
        {
            p.settledMinY = Mathf.Min(p.settledMinY,y);
            p.settledMaxY = Mathf.Max(p.settledMaxY,y);
        }
        if ((!p.landedObserved || now - p.landingTime < .8) && now-p.dropStartTime < 3.5)
            return;
        bool landed = p.landedObserved && cc.isGrounded && Mathf.Abs(y-1f) <= cc.skinWidth + .03f;
        bool stable = landed && now-p.landingTime >= .8 && p.settledMaxY-p.settledMinY <= cc.skinWidth + .03f;
        p.checks.Add(new UnityTutorTools.Check { label = "Gravity: airborne and falling",
            passed = p.airborneObserved && p.downwardObserved && p.dropHeight-p.lowestY > 1.7f,
            detail = "Start Y=" + p.dropHeight.ToString("F3") + "; lowest Y=" + p.lowestY.ToString("F3") +
            "; airborne=" + p.airborneObserved + "; downward=" + p.downwardObserved + "; frames=" + p.dropFrames });
        p.checks.Add(new UnityTutorTools.Check { label = "Gravity: landing and grounded stability",
            passed = landed && stable, detail = "Landed=" + p.landedObserved + "; grounded=" + cc.isGrounded +
            "; final Y=" + y.ToString("F3") + "; grounded height range=" + p.settledMinY.ToString("F3") +
            ".." + p.settledMaxY.ToString("F3") + "; fall time=" +
            (p.landedObserved ? (p.landingTime-p.dropStartTime).ToString("F3") : "not landed") +
            "; foreground observed during phase=" + p.phaseForeground });
        p.completed = true;
    }
    private static void Finish(string status, string detail)
    {
        var p = probe; probe = null;
        var errors = new List<string>();
        void Cleanup(Action a) { try { a(); } catch(Exception e) { errors.Add(e.Message); } }
        Cleanup(()=> PlayerLoop.SetPlayerLoop(RemoveSampler(PlayerLoop.GetCurrentPlayerLoop())));
        Cleanup(()=> {if(p.interactionTest)Application.logMessageReceived-=InteractionLog;});
        Cleanup(()=> {if(p.nonInteractable!=null){p.nonInteractable.SetActive(false);UnityEngine.Object.Destroy(p.nonInteractable);}});
        Cleanup(()=> {
            if(p.isolatedInteractionCollider!=null)
            {
                p.isolatedInteractionCollider.enabled=p.isolatedInteractionColliderEnabled;
                Physics.SyncTransforms();
            }
        });
        Cleanup(()=> {
            if(p.interactionPoseCaptured)
            {
                if(p.interactionTarget!=null)p.interactionTarget.transform.position=p.interactionOldPosition;
                if(p.player!=null)p.player.transform.rotation=p.interactionOldRotation;
                Physics.SyncTransforms();
            }
        });
        Cleanup(()=> {if(p.lookRestricted && p.lookAsset!=null)p.lookAsset.devices=p.oldLookDevices;});
        Cleanup(()=> { if(p.follow!=null && p.followOffset!=null) p.followOffset.SetValue(p.follow,p.oldOffset); });
        Cleanup(()=> { if (p.keyboard != null && p.keyboard.added) InputSystem.RemoveDevice(p.keyboard); });
        Cleanup(()=> { if (p.mouse != null && p.mouse.added) InputSystem.RemoveDevice(p.mouse); });
        Cleanup(()=> { if (p.player != null) {
            if (!string.IsNullOrEmpty(p.oldScheme) && p.oldDevices.All(d=>d.added))
                p.player.SwitchCurrentControlScheme(p.oldScheme,p.oldDevices);
            p.player.neverAutoSwitchControlSchemes = p.oldAuto;
        }});
        Cleanup(()=> {
            InputSystem.settings = p.settings;
            p.settings.hideFlags = p.originalFlags;
        });
        Cleanup(()=> { Application.runInBackground = p.oldRun; });
        Cleanup(()=> { if(p.temporary != null) UnityEngine.Object.DestroyImmediate(p.temporary); });
        if(errors.Count > 0) { status = "INCONCLUSIVE"; detail += "; cleanup: " + string.Join("; ",errors); }
        var result = UnityTutorTools.State(p.command,status,detail + "; background observed=" + p.sawBackground + "; foreground observed=" + p.sawForeground);
        result.checks = p.checks.ToArray();
        UnityTutorTools.Reply(p.command,result);
    }
#endif
}
