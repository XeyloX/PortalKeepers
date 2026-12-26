using System;
using System.Linq;
using NUnit.Framework;
using TutorStudy;
using UnityEngine;

namespace TutorStudy.Tests
{
    public sealed class TutorV134InputRegression
    {
        [Test]
        public void InputPhaseGamepadAndTouchValidationAreBounded()
        {
            VirtualInput.Validate(new[] {
                new InputPhase {
                    duration = .4f,
                    gamepadButtons = new[] {"south", "DpadUp", "leftShoulder"},
                    leftStickX = .5f, leftStickY = -1f, rightStickX = 1f, rightStickY = 0f,
                    leftTrigger = 1f, rightTrigger = .25f
                },
                new InputPhase {
                    duration = .4f,
                    touches = new[] {new TouchPoint {id = 1, x = 0f, y = 0f}, new TouchPoint {id = 64, x = 1f, y = 1f}}
                },
                new InputPhase {duration = .2f, touches = Array.Empty<TouchPoint>()}
            });

            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, gamepadButtons = Enumerable.Repeat("south", 15).ToArray()}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, gamepadButtons = new[] {"unknown"}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, gamepadButtons = new[] {"south", "SOUTH"}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, leftStickX = float.NaN}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, leftStickY = 1.01f}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, rightStickX = -1.01f}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, leftTrigger = -0.01f}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, rightTrigger = 1.01f}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, rightTrigger = float.PositiveInfinity}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = Enumerable.Range(1, 11)
                    .Select(i => new TouchPoint {id = i, x = .5f, y = .5f}).ToArray()}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = new TouchPoint[] {null}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = new[] {new TouchPoint {id = 0, x = .5f, y = .5f}}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = new[] {new TouchPoint {id = 1, x = .5f, y = .5f}, new TouchPoint {id = 1, x = .2f, y = .2f}}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = new[] {new TouchPoint {id = 1, x = 1.01f, y = .5f}}}
            }));
            Assert.Throws<ArgumentException>(() => VirtualInput.Validate(new[] {
                new InputPhase {duration = .1f, touches = new[] {new TouchPoint {id = 1, x = .5f, y = float.NaN}}}
            }));
        }

        [Test]
        public void InputPhaseGamepadAndTouchTransportClassificationIsTruthful()
        {
            var gamepad = new[] {new InputPhase {duration = .2f, leftStickY = 1f}};
            Assert.IsTrue(VirtualInput.UsesGamepad(gamepad));
            Assert.IsFalse(VirtualInput.UsesTouch(gamepad));
            Assert.IsFalse(VirtualInput.UsesKeyboardMouse(gamepad));

            var touch = new[] {new InputPhase {duration = .2f, touches = new[] {new TouchPoint {id = 1, x = .5f, y = .5f}}}};
            Assert.IsTrue(VirtualInput.UsesTouch(touch));
            Assert.IsFalse(VirtualInput.UsesGamepad(touch));
            Assert.IsFalse(VirtualInput.UsesKeyboardMouse(touch));

            var keyboard = new[] {new InputPhase {duration = .2f, keys = new[] {"W"}}};
            Assert.IsTrue(VirtualInput.UsesKeyboardMouse(keyboard));
            Assert.IsFalse(VirtualInput.UsesGamepad(keyboard));
            Assert.IsFalse(VirtualInput.UsesTouch(keyboard));

            var neutral = new[] {new InputPhase {duration = .2f}};
            Assert.IsFalse(VirtualInput.UsesKeyboardMouse(neutral));
            Assert.IsFalse(VirtualInput.UsesGamepad(neutral));
            Assert.IsFalse(VirtualInput.UsesTouch(neutral));

            var mixed = new[] {
                new InputPhase {duration = .2f, keys = new[] {"W"}, leftStickY = 1f},
                new InputPhase {duration = .2f, touches = Array.Empty<TouchPoint>()}
            };
            Assert.IsTrue(VirtualInput.UsesKeyboardMouse(mixed));
            Assert.IsTrue(VirtualInput.UsesGamepad(mixed));
            Assert.IsFalse(VirtualInput.UsesTouch(mixed), "An empty touch release array alone does not require a touchscreen.");

            var phase = new InputPhase {
                duration = .5f,
                keys = new[] {"W"},
                leftStickX = .5f, leftStickY = -.25f, rightTrigger = .75f,
                gamepadButtons = new[] {"south"},
                touches = new[] {new TouchPoint {id = 1, x = .25f, y = .5f}}
            };
            string described = VirtualInput.DescribePhase(phase);
            StringAssert.Contains("keys=W", described);
            StringAssert.Contains("gamepad=", described);
            StringAssert.Contains("south", described);
            StringAssert.Contains("touches=1@0.25,0.50", described);
            Assert.LessOrEqual(described.Length, 240);
            StringAssert.Contains("touches=release", VirtualInput.DescribePhase(new InputPhase {duration = .1f, touches = Array.Empty<TouchPoint>()}));

            string json = JsonUtility.ToJson(phase);
            var restored = JsonUtility.FromJson<InputPhase>(json);
            Assert.AreEqual(1, restored.gamepadButtons.Length);
            Assert.AreEqual("south", restored.gamepadButtons[0]);
            Assert.AreEqual(.5f, restored.leftStickX);
            Assert.AreEqual(.75f, restored.rightTrigger);
            Assert.AreEqual(1, restored.touches.Length);
            Assert.AreEqual(.25f, restored.touches[0].x);
            VirtualInput.Validate(new[] {restored});
        }

        [Test]
        public void GameplayVerificationPlansRepresentGamepadAndTouchWithoutExecution()
        {
            var catalog = TutorGameplayVerification.GetCatalog();
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "gamepad-move" && p.category == "input"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "gamepad-jump" && p.category == "input"));
            Assert.IsTrue(catalog.patterns.Any(p => p.id == "touch-drag-look" && p.category == "input"));
            Assert.IsTrue(catalog.limitations.Any(l => l.Contains("gamepad") && l.Contains("touch")));
            Assert.IsTrue(catalog.limitations.Any(l => l.Contains("input.observe")));

            var gamepad = TutorGameplayVerification.CreatePlan("input", "gamepad-move", "Player", 11, 1, false, "none");
            Assert.AreEqual(1, gamepad.cases.Length);
            Assert.IsTrue(gamepad.readOnly && gamepad.deterministic && !gamepad.progressMutation);
            Assert.IsTrue(gamepad.cases[0].phases.Any(p => p.leftStickY == 1f));
            Assert.IsTrue(gamepad.cases[0].prerequisites.Any(p => p.id == "gamepad-transport" &&
                p.satisfied == VirtualInput.GamepadSupported));
            TutorGameplayVerification.ValidatePlan(gamepad);

            var jump = TutorGameplayVerification.CreatePlan("input", "gamepad-jump", "Player", 2, 0, false, "none");
            Assert.IsTrue(jump.cases[0].phases[0].gamepadButtons.Contains("south"));
            Assert.AreEqual(2, jump.cases[0].assertions.Length);
            Assert.IsTrue(jump.cases[0].assertions.All(a => a.kind == "grounded"));
            TutorGameplayVerification.ValidatePlan(jump);

            var touch = TutorGameplayVerification.CreatePlan("input", "touch-drag-look", "Player", 3, 0, false, "none");
            Assert.IsTrue(touch.cases[0].phases.Any(p => p.touches != null && p.touches.Length > 0));
            Assert.IsTrue(touch.cases[0].phases.Any(p => p.touches != null && p.touches.Length == 0));
            Assert.IsTrue(touch.cases[0].prerequisites.Any(p => p.id == "touch-transport" &&
                p.satisfied == VirtualInput.TouchSupported));
            TutorGameplayVerification.ValidatePlan(touch);

            var inputSuite = TutorGameplayVerification.CreatePlan("input", "", "Player", 0, 0, false, "none");
            Assert.AreEqual(5, inputSuite.cases.Length);
            var all = TutorGameplayVerification.CreatePlan("all", "", "Player", 0, 0, false, "none");
            Assert.AreEqual(12, all.cases.Length);
            Assert.LessOrEqual(all.cases.Length, TutorGameplayVerification.MaxCases);
        }

        [Test]
        public void BridgeAndPortableFacadeExposeInputModesAndPhysicalObservationBoundaries()
        {
            Assert.IsTrue(LocalBridge.IsMutating("input.observe"));
            Assert.IsTrue(LocalBridge.IsGated("input.observe"));
            Assert.IsFalse(LocalBridge.IsReadOnly("input.observe"));
            Assert.IsTrue(LocalBridge.IsReadOnly("input.status"));

            var status = LocalBridge.Inspect(new LocalBridge.Request {id = "v134-status", action = "status"});
            Assert.AreEqual("OK", status.status, status.detail);
            Assert.IsNotNull(status.capabilities);
            if(VirtualInput.Available)
            {
                CollectionAssert.Contains(status.capabilities, "input.sequence");
                CollectionAssert.Contains(status.capabilities, "input.gamepad");
                CollectionAssert.Contains(status.capabilities, "input.touch");
            }
            else
            {
                CollectionAssert.Contains(status.capabilities, "input.unsupported");
                CollectionAssert.DoesNotContain(status.capabilities, "input.gamepad");
                CollectionAssert.DoesNotContain(status.capabilities, "input.touch");
            }
            if(PhysicalInput.Available) CollectionAssert.Contains(status.capabilities, "input.observe");
            else CollectionAssert.DoesNotContain(status.capabilities, "input.observe");

            Assert.AreEqual("tutor-physical-input-1", PhysicalInput.Schema);
            Assert.AreEqual(64, PhysicalInput.MaxSamples);
            Assert.AreEqual(8, PhysicalInput.MaxDevices);
            PhysicalInput.Validate(.1f);
            PhysicalInput.Validate(10f);
            Assert.Throws<ArgumentException>(() => PhysicalInput.Validate(0f));
            Assert.Throws<ArgumentException>(() => PhysicalInput.Validate(.05f));
            Assert.Throws<ArgumentException>(() => PhysicalInput.Validate(10.1f));
            Assert.Throws<ArgumentException>(() => PhysicalInput.Validate(float.NaN));
            Assert.Throws<ArgumentException>(() => PhysicalInput.Validate(float.PositiveInfinity));

            var report = new PhysicalInputReport();
            Assert.AreEqual("tutor-physical-input-1", report.schema);
            Assert.IsTrue(report.focusedOnly && report.activeOnlyWhileFocused && report.virtualDevicesExcluded);
            Assert.IsFalse(report.backgroundCapture);
            Assert.IsFalse(report.hardwareIdentityVerified);
            Assert.IsFalse(report.progressMutation);

            if(!PhysicalInput.Available)
            {
                var unsupported = Assert.Throws<InvalidOperationException>(() => PhysicalInput.Start(null, 1f, true));
                StringAssert.Contains("optional Input System support is unavailable", unsupported.Message);
            }
            else
            {
                var approval = Assert.Throws<InvalidOperationException>(() => PhysicalInput.Start(null, 1f, false));
                StringAssert.Contains("Explicit approval", approval.Message);
                var duration = Assert.Throws<ArgumentException>(() => PhysicalInput.Start(null, .05f, true));
                StringAssert.Contains("duration", duration.Message);
                var playmode = Assert.Throws<InvalidOperationException>(() => PhysicalInput.Start(null, 1f, true));
                StringAssert.Contains("Play mode", playmode.Message);
                var idle = LocalBridge.Inspect(new LocalBridge.Request {id = "v134-input-status", action = "input.status"});
                Assert.AreEqual("OK", idle.status, idle.detail);
                Assert.IsFalse(idle.busy);
            }
            Assert.IsFalse(PhysicalInput.Busy);
        }
    }
}
