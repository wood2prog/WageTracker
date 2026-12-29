namespace WageTracker.Infrastructure.Persistence;

/// <summary>
/// Database migrations, applied in order. The database's <c>PRAGMA user_version</c> records how many have run.
/// Never edit a migration that has shipped; add a new one.
/// </summary>
/// <remarks>
/// Storage conventions: IDs are Guid text; dates are "yyyy-MM-dd"; date-times are local, "yyyy-MM-ddTHH:mm:ss.fffffff",
/// so text comparison orders them; decimals are invariant-culture text so no precision is lost; enums are their names.
/// </remarks>
internal static class Schema
{
    public static readonly string[] Migrations =
    [
        """
        CREATE TABLE settings (
            id                              INTEGER PRIMARY KEY CHECK (id = 1),
            frequency                       TEXT NOT NULL,
            biweekly_anchor                 TEXT NULL,
            schedule_effective_from         TEXT NULL,
            payout_day_of_month             INTEGER NOT NULL,
            overtime_threshold_hours        TEXT NOT NULL,
            time_off_counts_toward_overtime INTEGER NOT NULL
        );

        CREATE TABLE time_off_types (
            id                    TEXT PRIMARY KEY,
            name                  TEXT NOT NULL,
            default_hours_per_day TEXT NOT NULL,
            kind                  TEXT NOT NULL,
            is_archived           INTEGER NOT NULL,
            sort_order            INTEGER NOT NULL
        );

        CREATE TABLE company_holidays (
            id          TEXT PRIMARY KEY,
            name        TEXT NOT NULL,
            rule_kind   TEXT NOT NULL,
            month       INTEGER NOT NULL,
            day         INTEGER NULL,
            day_of_week INTEGER NULL,
            occurrence  INTEGER NULL,
            sort_order  INTEGER NOT NULL
        );

        CREATE TABLE holiday_observed_dates (
            holiday_id TEXT NOT NULL REFERENCES company_holidays (id) ON DELETE CASCADE,
            year       INTEGER NOT NULL,
            date       TEXT NOT NULL,
            PRIMARY KEY (holiday_id, year)
        );

        CREATE TABLE employees (
            id                      TEXT PRIMARY KEY,
            first_name              TEXT NOT NULL,
            last_name               TEXT NOT NULL,
            birth_date              TEXT NOT NULL,
            hire_date               TEXT NOT NULL,
            end_date                TEXT NULL,
            employment_type         TEXT NOT NULL,
            compensation_type       TEXT NOT NULL,
            compensation_amount     TEXT NOT NULL,
            overtime_eligible       INTEGER NOT NULL,
            overtime_percentage     TEXT NOT NULL,
            vacation_days_permitted INTEGER NOT NULL
        );

        CREATE TABLE employee_time_off_hours (
            employee_id      TEXT NOT NULL REFERENCES employees (id) ON DELETE CASCADE,
            time_off_type_id TEXT NOT NULL REFERENCES time_off_types (id),
            hours_per_day    TEXT NOT NULL,
            PRIMARY KEY (employee_id, time_off_type_id)
        );

        CREATE TABLE time_entries (
            id          TEXT PRIMARY KEY,
            employee_id TEXT NOT NULL REFERENCES employees (id),
            start       TEXT NOT NULL,
            "end"       TEXT NOT NULL
        );
        CREATE INDEX ix_time_entries_employee_start ON time_entries (employee_id, start);

        CREATE TABLE time_off (
            id               TEXT PRIMARY KEY,
            employee_id      TEXT NOT NULL REFERENCES employees (id),
            date             TEXT NOT NULL,
            time_off_type_id TEXT NOT NULL REFERENCES time_off_types (id)
        );
        CREATE INDEX ix_time_off_employee_date ON time_off (employee_id, date);

        CREATE TABLE payroll_runs (
            id           TEXT PRIMARY KEY,
            period_start TEXT NOT NULL UNIQUE,
            period_end   TEXT NOT NULL,
            week_count   INTEGER NOT NULL,
            payout_date  TEXT NOT NULL,
            status       TEXT NOT NULL,
            locked_at    TEXT NULL
        );

        CREATE TABLE pay_statements (
            run_id                 TEXT NOT NULL REFERENCES payroll_runs (id) ON DELETE CASCADE,
            employee_id            TEXT NOT NULL REFERENCES employees (id),
            compensation_type      TEXT NOT NULL,
            hourly_rate            TEXT NOT NULL,
            overtime_multiplier    TEXT NOT NULL,
            base_pay               TEXT NOT NULL,
            overtime_pay           TEXT NOT NULL,
            deferred_overtime_pay  TEXT NOT NULL,
            vacation_days_paid_out INTEGER NOT NULL,
            vacation_payout        TEXT NOT NULL,
            PRIMARY KEY (run_id, employee_id)
        );

        CREATE TABLE pay_statement_weeks (
            run_id         TEXT NOT NULL,
            employee_id    TEXT NOT NULL,
            week_start     TEXT NOT NULL,
            worked_hours   TEXT NOT NULL,
            time_off_hours TEXT NOT NULL,
            overtime_hours TEXT NOT NULL,
            PRIMARY KEY (run_id, employee_id, week_start),
            FOREIGN KEY (run_id, employee_id) REFERENCES pay_statements (run_id, employee_id) ON DELETE CASCADE
        );
        """,

        """
        ALTER TABLE settings ADD COLUMN company_name TEXT NULL;
        ALTER TABLE settings ADD COLUMN company_logo BLOB NULL;
        ALTER TABLE settings ADD COLUMN backups_to_keep INTEGER NOT NULL DEFAULT 10;
        """,

        """
        ALTER TABLE employees ADD COLUMN time_recording TEXT NOT NULL DEFAULT 'Daily';

        CREATE TABLE weekly_hours (
            employee_id TEXT NOT NULL REFERENCES employees (id),
            week_start  TEXT NOT NULL,
            hours       TEXT NOT NULL,
            PRIMARY KEY (employee_id, week_start)
        );
        """,

        // Statements locked before this only knew overtime eligibility through the employee, so take it from there.
        """
        ALTER TABLE pay_statements ADD COLUMN overtime_eligible INTEGER NOT NULL DEFAULT 1;
        UPDATE pay_statements
        SET overtime_eligible = COALESCE((SELECT e.overtime_eligible FROM employees e WHERE e.id = pay_statements.employee_id), 0)
        WHERE compensation_type = 'Salary';
        """,

        // Each salaried week of a locked statement gets its share of the hours the base pay covered (base pay ÷
        // hourly rate), in proportion to the weekdays the employee was employed that week.
        """
        ALTER TABLE pay_statement_weeks ADD COLUMN salary_hours TEXT NULL;

        CREATE TEMP TABLE salary_week_days AS
        SELECT w.run_id, w.employee_id, w.week_start,
            CAST(s.base_pay AS REAL) AS base_pay, CAST(s.hourly_rate AS REAL) AS hourly_rate,
              (date(w.week_start, '+1 day') BETWEEN e.hire_date AND COALESCE(e.end_date, '9999-12-31'))
            + (date(w.week_start, '+2 day') BETWEEN e.hire_date AND COALESCE(e.end_date, '9999-12-31'))
            + (date(w.week_start, '+3 day') BETWEEN e.hire_date AND COALESCE(e.end_date, '9999-12-31'))
            + (date(w.week_start, '+4 day') BETWEEN e.hire_date AND COALESCE(e.end_date, '9999-12-31'))
            + (date(w.week_start, '+5 day') BETWEEN e.hire_date AND COALESCE(e.end_date, '9999-12-31')) AS days
        FROM pay_statement_weeks w
        JOIN pay_statements s ON s.run_id = w.run_id AND s.employee_id = w.employee_id
        JOIN employees e ON e.id = w.employee_id
        WHERE s.compensation_type = 'Salary';

        UPDATE pay_statement_weeks
        SET salary_hours = (
            SELECT printf('%.2f', CASE WHEN d.hourly_rate = 0 OR t.days = 0 THEN 0
                ELSE ROUND(d.base_pay / d.hourly_rate * d.days / t.days, 2) END)
            FROM salary_week_days d
            JOIN (SELECT run_id, employee_id, SUM(days) AS days FROM salary_week_days GROUP BY run_id, employee_id) t
                ON t.run_id = d.run_id AND t.employee_id = d.employee_id
            WHERE d.run_id = pay_statement_weeks.run_id AND d.employee_id = pay_statement_weeks.employee_id
                AND d.week_start = pay_statement_weeks.week_start)
        WHERE EXISTS (
            SELECT 1 FROM salary_week_days d
            WHERE d.run_id = pay_statement_weeks.run_id AND d.employee_id = pay_statement_weeks.employee_id
                AND d.week_start = pay_statement_weeks.week_start);

        DROP TABLE salary_week_days;
        """,

        // Locked runs keep the names and company details they were reported with. Runs locked before this take the current ones.
        """
        ALTER TABLE pay_statements ADD COLUMN employee_name TEXT NOT NULL DEFAULT '';
        UPDATE pay_statements
        SET employee_name = COALESCE(
            (SELECT e.first_name || ' ' || e.last_name FROM employees e WHERE e.id = pay_statements.employee_id), '');

        ALTER TABLE payroll_runs ADD COLUMN company_name TEXT NULL;
        ALTER TABLE payroll_runs ADD COLUMN company_logo BLOB NULL;
        UPDATE payroll_runs
        SET company_name = (SELECT company_name FROM settings WHERE id = 1),
            company_logo = (SELECT company_logo FROM settings WHERE id = 1);
        """,

        // The employees table holds the newest pay terms; this holds the ones they replaced. Existing employees have none.
        // Reopening a pay period deletes its run, so what was finalized is noted here.
        """
        CREATE TABLE employee_past_pay_terms (
            employee_id         TEXT NOT NULL REFERENCES employees (id) ON DELETE CASCADE,
            through_date        TEXT NOT NULL,
            employment_type     TEXT NOT NULL,
            compensation_type   TEXT NOT NULL,
            compensation_amount TEXT NOT NULL,
            overtime_eligible   INTEGER NOT NULL,
            overtime_percentage TEXT NOT NULL,
            PRIMARY KEY (employee_id, through_date)
        );

        CREATE TABLE payroll_reopenings (
            id           TEXT PRIMARY KEY,
            period_start TEXT NOT NULL,
            period_end   TEXT NOT NULL,
            finalized_at TEXT NULL,
            reopened_at  TEXT NOT NULL,
            reason       TEXT NOT NULL,
            gross_pay    TEXT NOT NULL
        );
        """,

        // Periods finalized before sending was tracked count as sent when they were finalized.
        """
        ALTER TABLE payroll_runs ADD COLUMN sent_at TEXT NULL;
        UPDATE payroll_runs SET sent_at = COALESCE(locked_at, period_end || 'T00:00:00.0000000');

        CREATE TABLE payroll_check_answers (
            period_start TEXT NOT NULL,
            check_key    TEXT NOT NULL,
            answered_at  TEXT NOT NULL,
            PRIMARY KEY (period_start, check_key)
        );
        """,

        // The birth date became optional. SQLite can't drop NOT NULL from a column, so a new column takes its place.
        """
        ALTER TABLE employees ADD COLUMN optional_birth_date TEXT NULL;
        UPDATE employees SET optional_birth_date = birth_date;
        ALTER TABLE employees DROP COLUMN birth_date;
        ALTER TABLE employees RENAME COLUMN optional_birth_date TO birth_date;
        """,

        // The company's details and the app's own preferences have nothing to do with payroll, so they get their own tables.
        """
        CREATE TABLE company_profile (
            id   INTEGER PRIMARY KEY CHECK (id = 1),
            name TEXT NULL,
            logo BLOB NULL
        );
        INSERT INTO company_profile (id, name, logo) SELECT 1, company_name, company_logo FROM settings;

        CREATE TABLE app_preferences (
            id          INTEGER PRIMARY KEY CHECK (id = 1),
            backup_days INTEGER NOT NULL
        );
        INSERT INTO app_preferences (id, backup_days) SELECT 1, backups_to_keep FROM settings;

        ALTER TABLE settings DROP COLUMN company_name;
        ALTER TABLE settings DROP COLUMN company_logo;
        ALTER TABLE settings DROP COLUMN backups_to_keep;
        """,

        "ALTER TABLE time_entries ADD COLUMN break_minutes INTEGER NOT NULL DEFAULT 0;",

        """
        ALTER TABLE settings ADD COLUMN unused_vacation TEXT NOT NULL DEFAULT 'PaidOut';
        ALTER TABLE pay_statements ADD COLUMN vacation_days_carried_over INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE pay_statements ADD COLUMN vacation_days_expired INTEGER NOT NULL DEFAULT 0;
        """,

        // Only added to: rows can't be changed or removed, even by the app.
        """
        CREATE TABLE change_log (
            id           INTEGER PRIMARY KEY AUTOINCREMENT,
            changed_at   TEXT NOT NULL,
            windows_user TEXT NOT NULL,
            about        TEXT NOT NULL,
            what         TEXT NOT NULL,
            before       TEXT NULL,
            after        TEXT NULL
        );
        CREATE TRIGGER change_log_no_update BEFORE UPDATE ON change_log
        BEGIN SELECT RAISE(ABORT, 'The change history cannot be edited.'); END;
        CREATE TRIGGER change_log_no_delete BEFORE DELETE ON change_log
        BEGIN SELECT RAISE(ABORT, 'The change history cannot be edited.'); END;
        """,

        """
        ALTER TABLE app_preferences ADD COLUMN backups_folder TEXT NULL;
        ALTER TABLE app_preferences ADD COLUMN second_backups_folder TEXT NULL;
        ALTER TABLE app_preferences ADD COLUMN lock_after_minutes INTEGER NOT NULL DEFAULT 15;
        ALTER TABLE app_preferences ADD COLUMN password_declined INTEGER NOT NULL DEFAULT 0;
        """,

        "ALTER TABLE app_preferences ADD COLUMN long_week_hours INTEGER NOT NULL DEFAULT 70;",

        // Null, as for everyone before, means only the hours in a week count toward overtime.
        "ALTER TABLE settings ADD COLUMN daily_overtime_threshold_hours TEXT NULL;",
    ];
}
