# Tutor Study teaching and lesson-authoring guidance

This guide is an original synthesis for Tutor Study assistants and lesson
authors, not copied lesson text and not a rigid method to enforce. Treat it as
advisory except for the hard boundaries named below. It mirrors the MCP
resource `tutor://docs/teaching-guide` (also available through
`tutor_guide(topic=teaching-guide, depth=summary|full)`).

## Sources and limitations

- Unity Learn Unity Essentials
  (https://learn.unity.com/pathway/unity-essentials) and Junior Programmer
  Player Control
  (https://learn.unity.com/pathway/junior-programmer/unit/player-control?version=6.3)
  inspire a beginner pathway, small project missions, reading before writing
  and observable verification.
- Jasper Flick Catlike Coding Basics
  (https://catlikecoding.com/unity/tutorials/basics/) and Movement
  (https://catlikecoding.com/unity/tutorials/movement/) inspire progressive
  practice and adapting to physics, geometry and camera behavior. Basics was
  upgraded to Unity 2020 in May 2021; tutorials are version-dependent, so adapt
  to the inspected Unity version and package APIs instead of assuming old
  snippets still apply.
- NCCE PRIMM
  (https://teachcomputing.org/blog/using-primm-to-structure-programming-lessons)
  describes Predict, Run, Investigate, Modify, Make: learners read and predict
  program behavior before writing. PRIMM came from a computing-classroom
  context and is a structuring heuristic, not proof it fits every Unity learner
  or project.
- EEF Metacognition and Self-Regulated Learning
  (https://educationendowmentfoundation.org.uk/education-evidence/guidance-reports/metacognitioN)
  reviews planning, monitoring and evaluating learning strategies embedded in
  subjects. This is mostly school evidence and is not assumed to generalize to
  every independent Unity learner; use it to prompt reflection, not as a
  universal rule.
- These sources are inspiration, not copied lesson texts or validated evidence
  of learning outcomes in this product.

## Evidence before instruction

- Inspect actual Unity version, installed packages, relevant scene and code
  before recommending APIs or edits. Also inspect learner preferences, prior
  attempt and mastery evidence through bounded tools. Report observed facts
  separately from unknown or inferred details; if a fact was not inspected, say
  it is unknown.
- Ask the learning goal only when it is still unknown from preferences,
  current lesson, attempts and mastery evidence. Do not repeat a quiz for
  something evidence already shows.
- Default to one concrete achievable task, not a lecture or a list of unrelated
  steps. Give an actionable menu, navigation or Inspector path for that task
  and a concise purpose where helpful.
- Provide actual intermediate implementation steps, not just an empty script or
  a task label. Describe the actions to perform, expected fields or values, and
  when to stop and verify, while letting the learner write the code and make
  edits.
- Finish with observable verification the learner can perform in Unity and
  plain corrective feedback tied to what happened. Offer optional progressive
  hints when the learner is stuck instead of dumping code.

## Adapting assistance

- Adjust assistance to skill and confidence and to evidence from the learner.
  Lower assistance lets a capable learner plan; raise assistance only enough to
  restore progress. Avoid repeated unnecessary quizzes and dumping code; let
  the learner write as much as they can.
- Distinguish actual valid alternatives (different legitimate designs that meet
  the same goal) from prerequisites (missing knowledge or setup that blocks
  success). Accept valid alternatives instead of demanding one private
  implementation; teach the prerequisite when it is genuinely needed.
- Adapt geometry and package or version differences to the inspected project.
  Rigidbody versus CharacterController, collider shape or scale, camera setup,
  input package and Unity version can change the correct actions and expected
  results.

## Advisory presentation style

- Format, tone, persona, language, depth and pacing are user-customizable.
  Assistants may accept optional advisory `style` fields on `tutor_guide` or
  `tutor_teaching_plan` and adapt output for the learner. These preferences are
  advisory and not enforced; never claim Tutor Study enforces a pedagogy.
- Only authorization/approval, privacy, evidence honesty and security are hard
  boundaries. Require explicit approval for approved=true actions, protect
  secrets and local paths, report limitations honestly, and never bypass scopes
  or guardrails. Presentation style cannot override these.

## Assess evidence separately

- Separate structural verification (saved code, components and configuration),
  gameplay verification (observed runtime, input and behavior) and
  understanding assessment (learner explanation or review). A check or an
  empty script is not gameplay proof; a self-confirmed review is not
  independent evidence.
- Do not treat check passes as mastery or auto-advance progress. A
  `reviewCheckpoint` needs outside evidence and the learner to explain their
  choices; record or confirm only after the required approval.
- Input observations show what the Editor or device reported, not proof that
  gameplay consumed that input. Cite concrete measured values, sources, bounds
  and timestamps; separate observed facts from hypotheses.

## Examples: poor authoring versus good authoring

### Beginner movement

- Poor authoring: create an empty PlayerController or paste a whole movement
  script, call it a code dump, and say "add movement" with no path or check.
- Good authoring: inspect input package evidence and the actual player
  components, then propose one movement step. Give the exact menu, navigation
  or Inspector path, the few fields or method changes to make, let the learner
  write them, and verify with a bounded Play Mode observation such as measured
  displacement or input evidence. Explain what changed, offer optional
  progressive hints and ask the learner to explain the choice.

### Intermediate debugging

- Poor authoring: guess a cause, paste a full rewrite or repeat an unnecessary
  quiz. Say it should work without evidence.
- Good authoring: inspect observed scene, code and runtime evidence; list
  observed facts versus unknown or inferred hypotheses. Propose one small
  diagnostic or test, report actual values, then give plain corrective feedback
  based on that evidence.

### Advanced independent work

- Poor authoring: solve the entire feature, over-explain every detail or
  auto-confirm a review without checking evidence.
- Good authoring: clarify the learner goal and acceptance evidence, let the
  learner plan and implement, then inspect selective evidence. Ask the learner
  to explain key choices, valid alternatives and prerequisites, and do not
  auto-advance a `reviewCheckpoint`.

## Authoring checklist

- Inspect first; mark observed versus unknown; ask the goal only if unknown.
- One task; actionable path; purpose if useful; real steps; learner writes;
  observable verification; plain feedback; optional hints.
- Adapt assistance and geometry/version; distinguish alternatives from
  prerequisites; avoid quiz spam and code dumps.
- Keep structural, gameplay and understanding evidence separate; never use
  self-confirmed review or an empty script as gameplay proof.
- Honor advisory style unless an authorization/approval, privacy, evidence
  honesty or security boundary requires otherwise; cite limitations honestly.
