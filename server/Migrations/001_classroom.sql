CREATE TABLE teachers (
    id uuid PRIMARY KEY,
    username text NOT NULL UNIQUE,
    password_hash text NOT NULL
);
CREATE TABLE classrooms (
    id uuid PRIMARY KEY,
    teacher_id uuid NOT NULL REFERENCES teachers(id),
    name text NOT NULL,
    join_code text NOT NULL UNIQUE
);
CREATE TABLE memberships (
    id uuid PRIMARY KEY,
    classroom_id uuid NOT NULL REFERENCES classrooms(id),
    alias text NOT NULL,
    token_hash text NOT NULL UNIQUE
);
CREATE TABLE assignments (
    id uuid PRIMARY KEY,
    classroom_id uuid NOT NULL REFERENCES classrooms(id),
    mission_id text NOT NULL,
    pack_id text NOT NULL,
    pack_version integer NOT NULL CHECK (pack_version > 0),
    UNIQUE (classroom_id, mission_id, pack_id, pack_version)
);
CREATE TABLE attempts (
    id text PRIMARY KEY,
    assignment_id uuid NOT NULL REFERENCES assignments(id),
    membership_id uuid NOT NULL REFERENCES memberships(id),
    completed boolean NOT NULL DEFAULT false
);
CREATE TABLE learning_events (
    id text PRIMARY KEY,
    attempt_id text NOT NULL REFERENCES attempts(id),
    sequence bigint NOT NULL CHECK (sequence > 0),
    kind text NOT NULL,
    job_run_id text,
    challenge_id text,
    outcome text,
    misconception_id text,
    UNIQUE (attempt_id, sequence)
);
CREATE UNIQUE INDEX one_outcome_per_job ON learning_events (attempt_id, job_run_id)
    WHERE kind = 'job_outcome';
CREATE INDEX attempts_assignment ON attempts (assignment_id, membership_id);
