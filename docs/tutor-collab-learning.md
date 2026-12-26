# Tutor Study collaborative learning and profiles (v1.21.0)

`tutor-collab-learning-1` provides local, bounded collaborative learning metadata
through read-only `collab.learning` / MCP `tutor_collab_learning` and approved
local mutations via `collab.participant` / `collab.objective` or
`tutor_collab_action`. It stores up to 16 participant profiles and 64 shared
objectives in atomic local JSON. Participants have portable ids, roles,
independent-AI declaration and explicit consent to share. Publishing an
objective requires owner consent and consenting registered peers (max 8);
only the owner may complete it. Duplicate titles and withdrawn consent appear
as bounded conflicts. Read-only reports hide display names, trust keys and
paths, filter by viewer, mark ownership/visibility, include a six-step
independent two-developer procedure and never auto-connect/disconnect Scene
Fusion, modify shared scenes or mutate learner progress. All mutations require
explicit approval and remain local; independent AI status is not proof of
mastery and live two-developer/Scene Fusion acceptance remains external.
