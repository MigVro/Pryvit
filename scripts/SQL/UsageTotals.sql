USE Subscriptions;

SELECT UsageYear,
	UsageMonth,
	RowCnt,
	MonthlyCost
FROM dbo.DailyCostByUsageYearMonth
ORDER BY UsageYear DESC,
	UsageMonth DESC;

SELECT ROUND(SUM([Cost]), 3) AS Total
FROM [Subscriptions].[dbo].[DailyCost];

SELECT TOP (10) *
FROM dbo.DailyCost
WHERE Cost <> 0.00
ORDER BY RetrievedAtUtc DESC,
	UsageDate DESC
