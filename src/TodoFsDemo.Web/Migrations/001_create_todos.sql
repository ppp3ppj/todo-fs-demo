-- Todos. Dates are ISO-8601 text. The CHECKs keep `status` and its detail
-- column consistent, so a bad row cannot be written even by hand.
CREATE TABLE todos (
    id            INTEGER PRIMARY KEY AUTOINCREMENT,
    title         TEXT NOT NULL,
    due           TEXT NOT NULL,
    status        TEXT NOT NULL
                  CHECK (status IN ('pending', 'in_progress', 'done', 'cancelled')),
    started_at    TEXT,
    completed_at  TEXT,
    cancel_reason TEXT,
    CHECK ((status = 'in_progress') = (started_at IS NOT NULL)),
    CHECK ((status = 'done') = (completed_at IS NOT NULL)),
    CHECK ((status = 'cancelled') = (cancel_reason IS NOT NULL))
);
