-- GastoGuru demo data
-- 1) Register the demo account in the app first (for example demo@gastoguru.com, password Demo@123).
-- 2) Put its email in @Email below, then run this whole script on the SAME database the app uses.
-- 3) You can run it again any time: it clears that account's data first and rebuilds it.
SET NOCOUNT ON;

DECLARE @Email nvarchar(256) = N'demo@gastoguru.com';
DECLARE @uid nvarchar(450) = (SELECT TOP 1 Id FROM AspNetUsers WHERE NormalizedEmail = UPPER(@Email));

IF @uid IS NULL
BEGIN
    RAISERROR('No account with that email. Register it in the app first.', 16, 1);
    RETURN;
END

DECLARE @today date = CAST(GETDATE() AS date);

-- Start clean (deleting goals also deletes their entries)
DELETE FROM Expenses WHERE UserId = @uid;
DELETE FROM CategoryBudgets WHERE UserId = @uid;
DELETE FROM PlannedEvents WHERE UserId = @uid;
DELETE FROM Goals WHERE UserId = @uid;

-- Profile: PHP 8,000 allowance a month, PHP 500 general savings, setup finished
IF EXISTS (SELECT 1 FROM UserProfiles WHERE UserId = @uid)
    UPDATE UserProfiles
    SET DisplayName = N'Demo Student', MonthlyAllowance = 8000, SavingsGoal = 500,
        AllowanceFrequency = N'Monthly', ResetDay = 1, IncomeType = N'Allowance', OnboardingDone = 1
    WHERE UserId = @uid;
ELSE
    INSERT INTO UserProfiles (UserId, DisplayName, MonthlyAllowance, SavingsGoal, AllowanceFrequency, ResetDay, IncomeType, OnboardingDone)
    VALUES (@uid, N'Demo Student', 8000, 500, N'Monthly', 1, N'Allowance', 1);

-- 45 days of everyday spending
DECLARE @i int = 1, @d date, @dow int;
WHILE @i <= 45
BEGIN
    SET @d = DATEADD(day, -@i, @today);
    SET @dow = DATEDIFF(day, '19000101', @d) % 7;   -- 0 = Monday ... 6 = Sunday

    INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
    VALUES (@uid, 55 + (@i * 7 % 4) * 10,
            CHOOSE(@i % 6 + 1, N'jollibee lunch', N'sud-an sa carinderia', N'siomai rice', N'milk tea', N'pancit canton', N'baon snacks'),
            N'Food', @d, GETUTCDATE());

    IF @dow < 5
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 26, N'pamasahe papunta school', N'Transport', @d, GETUTCDATE()),
               (@uid, 26, N'jeep fare pauwi', N'Transport', @d, GETUTCDATE());

    IF @i % 7 = 0
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 50, N'gosurf 50', N'Load/Internet', @d, GETUTCDATE());

    IF @i % 7 = 3
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 120, N'laundry', N'Bills', @d, GETUTCDATE());

    IF @i % 11 = 0
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 25, N'xerox module', N'School Supplies', @d, GETUTCDATE());

    IF @i % 23 = 0
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 80, N'notebook', N'School Supplies', @d, GETUTCDATE());

    IF @i % 14 = 0
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 100, N'ml diamonds', N'Entertainment', @d, GETUTCDATE());

    IF @i = 9
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 250, N'movie with friends', N'Entertainment', @d, GETUTCDATE());

    IF @i = 30
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 95, N'shampoo', N'Personal Needs', @d, GETUTCDATE());

    IF @i = 20
        INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
        VALUES (@uid, 300, N'birthday gift', N'Others', @d, GETUTCDATE());

    SET @i += 1;
END

-- Last August's school expenses, so the planner can spot the yearly spike
DECLARE @aug date = DATEFROMPARTS(CASE WHEN MONTH(@today) >= 9 THEN YEAR(@today) ELSE YEAR(@today) - 1 END, 8, 12);
INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
VALUES (@uid, 1800, N'school supplies start of school year', N'School Supplies', @aug, GETUTCDATE()),
       (@uid, 600, N'textbook', N'School Supplies', DATEADD(day, 2, @aug), GETUTCDATE());

-- A custom category, only if the account already has its categories (it gets them on first login)
IF EXISTS (SELECT 1 FROM Categories WHERE UserId = @uid)
BEGIN
    IF NOT EXISTS (SELECT 1 FROM Categories WHERE UserId = @uid AND Name = N'Fitness')
        INSERT INTO Categories (UserId, Name, Color, IsDefault) VALUES (@uid, N'Fitness', N'#e0568f', 0);

    INSERT INTO Expenses (UserId, Amount, Note, Category, SpentOn, CreatedAt)
    VALUES (@uid, 200, N'gym fee', N'Fitness', DATEADD(day, -5, @today), GETUTCDATE());
END
ELSE
    PRINT 'Log in once first, then run this script again to also get the Fitness category.';

-- Monthly limits per category
INSERT INTO CategoryBudgets (UserId, CategoryName, LimitAmount)
VALUES (@uid, N'Food', 2500), (@uid, N'Transport', 1300), (@uid, N'Entertainment', 500);

-- Yearly needs
INSERT INTO PlannedEvents (UserId, Name, CategoryName, Month, EstimatedAmount)
VALUES (@uid, N'School supplies (start of school year)', N'School Supplies', 8, 1800),
       (@uid, N'Enrollment and misc. fees', N'Bills', 8, 3000),
       (@uid, N'2nd semester supplies', N'School Supplies', 1, 800),
       (@uid, N'Christmas gifts', N'Others', 12, 1000);

-- Goals: a laptop by installment (with some savings so far) and a phone in cash
INSERT INTO Goals (UserId, Name, Price, PaymentType, DownPayment, InstallmentMonths, InterestRatePerYear, SavedSoFar, Priority, CreatedAt)
VALUES (@uid, N'Laptop', 35000, N'Installment', 5000, 12, 6, 1500, 1, GETUTCDATE());
DECLARE @laptop int = SCOPE_IDENTITY();

INSERT INTO GoalEntries (GoalId, UserId, Amount, Note, CreatedAt)
VALUES (@laptop, @uid, 1000, NULL, DATEADD(day, -25, GETDATE())),
       (@laptop, @uid, 500, NULL, DATEADD(day, -8, GETDATE()));

INSERT INTO Goals (UserId, Name, Price, PaymentType, DownPayment, InstallmentMonths, InterestRatePerYear, SavedSoFar, Priority, CreatedAt)
VALUES (@uid, N'Phone', 12000, N'Cash', 0, 12, 0, 0, 2, GETUTCDATE());

SELECT (SELECT COUNT(*) FROM Expenses WHERE UserId = @uid) AS Expenses,
       (SELECT COUNT(*) FROM Goals WHERE UserId = @uid) AS Goals,
       (SELECT COUNT(*) FROM PlannedEvents WHERE UserId = @uid) AS YearlyNeeds;
