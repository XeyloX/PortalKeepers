using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

// Isolated generic gameplay fixture for reusable interaction, inventory,
// health and UI state/event verification. It stores no persistence data and
// performs no external or file operations.
public class TutorScenarioFixture : MonoBehaviour
{
    public int interactionCount, inventoryCount, damageEvents, healEvents, uiEvents;
    public float health = 100f;
    public bool doorOpen, uiVisible;

    private PlayerInput input;
    private InputAction interact, damage, heal, toggleUi;

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
    }

    private void Update()
    {
        if(input == null || input.actions == null) return;
        if(interact == null) interact = input.actions.FindAction("Interact", false);
        if(damage == null) damage = input.actions.FindAction("Damage", false);
        if(heal == null) heal = input.actions.FindAction("Heal", false);
        if(toggleUi == null) toggleUi = input.actions.FindAction("ToggleUi", false);
        if(interact != null && interact.WasPressedThisFrame())
        {
            interactionCount++;
            inventoryCount++;
            doorOpen = !doorOpen;
        }
        if(damage != null && damage.WasPressedThisFrame())
        {
            damageEvents++;
            health = Mathf.Max(0f, health - 25f);
        }
        if(heal != null && heal.WasPressedThisFrame())
        {
            healEvents++;
            health = Mathf.Min(100f, health + 10f);
        }
        if(toggleUi != null && toggleUi.WasPressedThisFrame())
        {
            uiEvents++;
            uiVisible = !uiVisible;
        }
    }
}

public class TutorScenarioPlayTests
{
    private GameObject playerObject;
    private PlayerInput player;
    private TutorScenarioFixture fixture;
    private InputActionAsset actions;
    private Keyboard originalKeyboard;
    private Mouse originalMouse;
    private bool addedKeyboard, addedMouse;
    private InputSettings.UpdateMode originalUpdateMode;

    private class RuntimeState
    {
        public InputSettings Settings;
        public HideFlags Flags;
        public InputSettings.BackgroundBehavior Background;
        public InputSettings.EditorInputBehaviorInPlayMode EditorBehavior;
        public InputSettings.UpdateMode UpdateMode;
        public bool RunInBackground;
        public bool NeverAutoSwitch;
        public string Scheme;
        public InputDevice[] Devices;
        public int KeyboardCount;
        public int MouseCount;
        public int GamepadCount;
        public int TouchscreenCount;
        public int TutorVirtualDeviceCount;
        public int SettingsCount;
    }

    private static void SetBridge(bool reads, bool actionsEnabled)
    {
        if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
        if(LocalBridge.ActionsEnabled != actionsEnabled) LocalBridge.ToggleActions();
    }

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        if(PhysicalInput.Busy) PhysicalInput.Cancel();
        SetBridge(false, false);
        yield return null;

        originalUpdateMode = InputSystem.settings.updateMode;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;

        actions = ScriptableObject.CreateInstance<InputActionAsset>();
        var map = actions.AddActionMap("Gameplay");
        map.AddAction("Move", InputActionType.Button, "<Keyboard>/w", groups: "Keyboard&Mouse");
        map.AddAction("Interact", InputActionType.Button, "<Keyboard>/e", groups: "Keyboard&Mouse");
        map.AddAction("Damage", InputActionType.Button, "<Keyboard>/h", groups: "Keyboard&Mouse");
        map.AddAction("Heal", InputActionType.Button, "<Keyboard>/j", groups: "Keyboard&Mouse");
        map.AddAction("ToggleUi", InputActionType.Button, "<Keyboard>/u", groups: "Keyboard&Mouse");
        actions.AddControlScheme("Keyboard&Mouse")
            .WithBindingGroup("Keyboard&Mouse")
            .WithRequiredDevice<Keyboard>()
            .WithRequiredDevice<Mouse>();

        originalKeyboard = Keyboard.current;
        originalMouse = Mouse.current;
        addedKeyboard = originalKeyboard == null;
        addedMouse = originalMouse == null;
        if(originalKeyboard == null) originalKeyboard = InputSystem.AddDevice<Keyboard>();
        if(originalMouse == null) originalMouse = InputSystem.AddDevice<Mouse>();

        playerObject = new GameObject("Player");
        playerObject.SetActive(false);
        player = playerObject.AddComponent<PlayerInput>();
        playerObject.AddComponent<TutorMoveDriver>();
        fixture = playerObject.AddComponent<TutorScenarioFixture>();
        playerObject.AddComponent<CharacterController>();
        player.actions = actions;
        player.defaultActionMap = "Gameplay";
        player.defaultControlScheme = "Keyboard&Mouse";
        player.neverAutoSwitchControlSchemes = false;
        playerObject.SetActive(true);
        player.SwitchCurrentControlScheme("Keyboard&Mouse", originalKeyboard, originalMouse);
        yield return null;
        Assert.IsTrue(VirtualInput.Available, "Input System project should load optional support.");
        Assert.AreEqual(1, PlayerInput.all.Count);
        Assert.AreEqual(2, player.devices.Count);
        Assert.AreEqual("Keyboard&Mouse", player.currentControlScheme);
        Assert.IsNotNull(fixture);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        if(PhysicalInput.Busy) PhysicalInput.Cancel();
        SetBridge(false, false);
        yield return null;
        if(playerObject != null) UnityEngine.Object.Destroy(playerObject);
        if(actions != null) UnityEngine.Object.Destroy(actions);
        if(addedKeyboard && originalKeyboard != null && originalKeyboard.added) InputSystem.RemoveDevice(originalKeyboard);
        if(addedMouse && originalMouse != null && originalMouse.added) InputSystem.RemoveDevice(originalMouse);
        if(InputSystem.settings != null) InputSystem.settings.updateMode = originalUpdateMode;
        yield return null;
    }

    private RuntimeState CaptureState()
    {
        var s = InputSystem.settings;
        return new RuntimeState
        {
            Settings = s,
            Flags = s.hideFlags,
            Background = s.backgroundBehavior,
            EditorBehavior = s.editorInputBehaviorInPlayMode,
            UpdateMode = s.updateMode,
            RunInBackground = Application.runInBackground,
            NeverAutoSwitch = player.neverAutoSwitchControlSchemes,
            Scheme = player.currentControlScheme,
            Devices = player.devices.ToArray(),
            KeyboardCount = InputSystem.devices.OfType<Keyboard>().Count(),
            MouseCount = InputSystem.devices.OfType<Mouse>().Count(),
            GamepadCount = InputSystem.devices.OfType<Gamepad>().Count(),
            TouchscreenCount = InputSystem.devices.OfType<Touchscreen>().Count(),
            TutorVirtualDeviceCount = InputSystem.devices.Count(d => d != null && (d.name ?? "").StartsWith("TutorStudyVirtual", StringComparison.Ordinal)),
            SettingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length
        };
    }

    private void AssertRestored(RuntimeState before, string context)
    {
        Assert.IsFalse(VirtualInput.Busy, context + ": runner must not remain busy");
        Assert.AreSame(before.Settings, InputSystem.settings, context + ": InputSystem.settings reference was not restored");
        Assert.AreEqual(before.Flags, InputSystem.settings.hideFlags, context + ": settings hide flags");
        Assert.AreEqual(before.Background, InputSystem.settings.backgroundBehavior, context + ": background behavior");
        Assert.AreEqual(before.EditorBehavior, InputSystem.settings.editorInputBehaviorInPlayMode, context + ": editor input behavior");
        Assert.AreEqual(before.UpdateMode, InputSystem.settings.updateMode, context + ": update mode");
        Assert.AreEqual(before.RunInBackground, Application.runInBackground, context + ": runInBackground");
        Assert.AreEqual(before.NeverAutoSwitch, player.neverAutoSwitchControlSchemes, context + ": neverAutoSwitchControlSchemes");
        Assert.AreEqual(before.Scheme, player.currentControlScheme, context + ": control scheme");
        CollectionAssert.AreEquivalent(before.Devices, player.devices, context + ": paired devices");
        Assert.AreEqual(before.KeyboardCount, InputSystem.devices.OfType<Keyboard>().Count(), context + ": virtual keyboard was not removed");
        Assert.AreEqual(before.MouseCount, InputSystem.devices.OfType<Mouse>().Count(), context + ": virtual mouse was not removed");
        Assert.AreEqual(before.GamepadCount, InputSystem.devices.OfType<Gamepad>().Count(), context + ": virtual gamepad was not removed");
        Assert.AreEqual(before.TouchscreenCount, InputSystem.devices.OfType<Touchscreen>().Count(), context + ": virtual touchscreen was not removed");
        Assert.AreEqual(before.TutorVirtualDeviceCount, InputSystem.devices.Count(d => d != null && (d.name ?? "").StartsWith("TutorStudyVirtual", StringComparison.Ordinal)), context + ": Tutor virtual device leaked");
        Assert.AreEqual(before.SettingsCount, Resources.FindObjectsOfTypeAll<InputSettings>().Length, context + ": temporary settings leaked");
    }

    [UnityTest]
    public IEnumerator ScenarioPlansAreDeterministicReadOnlyAndPrerequisiteAware()
    {
        SetBridge(true, true);
        var catalog = TutorGameplayScenarios.GetCatalog();
        Assert.AreEqual(TutorGameplayScenarios.CatalogSchema, catalog.schema);
        Assert.IsTrue(catalog.readOnly);
        Assert.IsTrue(catalog.deterministic);
        Assert.IsTrue(catalog.bounded);
        Assert.IsTrue(catalog.requiresApproval);
        Assert.IsFalse(catalog.automaticReplay);
        Assert.IsFalse(catalog.progressMutation);
        Assert.AreEqual(TutorGameplayScenarios.FixtureComponent, catalog.fixtureComponent);
        CollectionAssert.AreEquivalent(
            new[] {"interaction-inventory", "health-damage-heal", "ui-toggle", "gameplay-loop"},
            catalog.scenarios.Select(s => s.id).ToArray());

        var first = TutorGameplayScenarios.CreatePlan("all", "Player");
        var second = TutorGameplayScenarios.CreatePlan("all", "Player");
        Assert.AreEqual(TutorGameplayScenarios.ScenarioPlanSchema, first.schema);
        Assert.IsTrue(first.readOnly);
        Assert.IsTrue(first.deterministic);
        Assert.IsTrue(first.bounded);
        Assert.IsFalse(first.progressMutation);
        Assert.AreEqual(4, first.cases.Length);
        CollectionAssert.AreEqual(first.cases.Select(c => c.id).ToArray(), second.cases.Select(c => c.id).ToArray());
        CollectionAssert.AreEqual(first.cases.Select(c => c.parametersJson).ToArray(), second.cases.Select(c => c.parametersJson).ToArray());
        TutorGameplayScenarios.ValidatePlan(first);
        foreach(var c in first.cases)
        {
            Assert.IsTrue(c.readOnlyPlan);
            Assert.IsTrue(c.cleanupRequired);
            Assert.IsTrue(c.deterministic);
            Assert.IsTrue(c.assertions.Any(a => a.kind == "propertyChange"));
            Assert.IsTrue(c.prerequisites.Single(p => p.id == "fixture-component").satisfied, c.pattern);
            Assert.IsTrue(c.prerequisites.Single(p => p.id == "cleanup-contract").satisfied);
            Assert.LessOrEqual(c.estimatedDurationSeconds, 20f);
        }
        Assert.IsFalse(VirtualInput.Busy, "Planning must not start input.");
        Assert.IsFalse(PhysicalInput.Busy, "Planning must not start observation.");
        Assert.AreEqual(0, fixture.interactionCount);
        Assert.AreEqual(0, fixture.inventoryCount);
        Assert.AreEqual(0, fixture.damageEvents);
        Assert.AreEqual(0, fixture.healEvents);
        Assert.AreEqual(0, fixture.uiEvents);
        Assert.AreEqual(100f, fixture.health);
        Assert.IsFalse(fixture.doorOpen);
        Assert.IsFalse(fixture.uiVisible);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ApprovedGameplayLoopScenarioExecutesChangesStateRestoresAndDoesNotReplay()
    {
        SetBridge(true, true);
        var plan = TutorGameplayScenarios.CreatePlan("gameplay-loop", "Player");
        Assert.AreEqual(1, plan.cases.Length);
        var planCase = plan.cases[0];
        var before = CaptureState();
        var request = new LocalBridge.Request
        {
            id = Guid.NewGuid().ToString("N"), action = "input.sequence", approved = true,
            phases = planCase.phases, measurements = planCase.measurements
        };
        LocalBridge.Response result = null;
        yield return TutorInputPlayTests.SendFinal(request, r => result = r);
        Assert.IsNotNull(result);
        Assert.AreEqual("OK", result.status, result.detail + " :: " +
            string.Join(" | ", (result.checks ?? Array.Empty<RuntimeChecks.Check>()).Select(c => c.label + "=" + c.detail)));
        Assert.IsNotNull(result.cleanup);
        Assert.AreEqual("full", result.cleanup.overall);
        Assert.AreEqual(planCase.assertions.Length, result.checks.Length);
        Assert.IsTrue(result.checks.All(c => c.passed), string.Join(" | ",
            result.checks.Where(c => !c.passed).Select(c => c.label + ": " + c.detail)));
        Assert.AreEqual(1, fixture.interactionCount);
        Assert.AreEqual(1, fixture.inventoryCount);
        Assert.IsTrue(fixture.doorOpen);
        Assert.AreEqual(85f, fixture.health, .001f);
        Assert.AreEqual(1, fixture.damageEvents);
        Assert.AreEqual(1, fixture.healEvents);
        Assert.IsTrue(fixture.uiVisible);
        Assert.AreEqual(1, fixture.uiEvents);
        Assert.Greater(playerObject.transform.position.z, .05f, "Gameplay loop should move forward during the walk phase.");

        var outcome = TutorGameplayVerification.Classify(planCase, result);
        Assert.AreEqual("passed", outcome.status, outcome.summary);
        Assert.IsTrue(outcome.passed);
        Assert.AreEqual(0, outcome.missingAssertions.Length);
        Assert.IsTrue(outcome.checkEvidence.Any(c => c.label == "Net interaction count is one" && c.passed));
        Assert.IsTrue(outcome.measurementEvidence.Any(m => m.kind == "displacement" && m.valid));
        var compare = TutorGameplayVerification.CompareOutcome(outcome, outcome);
        Assert.IsTrue(compare.compatible);
        Assert.IsFalse(compare.regression);
        Assert.IsFalse(compare.statusChanged);
        AssertRestored(before, "gameplay loop scenario");

        yield return new WaitForSecondsRealtime(.35f);
        Assert.IsFalse(VirtualInput.Busy, "Completed sequence must not be replayed automatically.");
        Assert.AreEqual(1, fixture.interactionCount);
        Assert.AreEqual(1, fixture.inventoryCount);
        Assert.IsTrue(fixture.doorOpen);
        Assert.AreEqual(85f, fixture.health, .001f);
        Assert.AreEqual(1, fixture.damageEvents);
        Assert.AreEqual(1, fixture.healEvents);
        Assert.IsTrue(fixture.uiVisible);
        Assert.AreEqual(1, fixture.uiEvents);
    }
}
