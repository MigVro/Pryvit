USE Subscriptions;

SELECT *
FROM dbo.DailyCostByUsageYearMonth
ORDER BY UsageYear DESC,
	UsageMonth DESC;

SELECT ROUND(SUM([Cost]), 3) AS Total
FROM [Subscriptions].[dbo].[DailyCost];
