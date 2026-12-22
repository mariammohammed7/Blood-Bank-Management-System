
USE BLOOD_bANK_NETWORK;
GO
DECLARE @sql NVARCHAR(400);
SELECT @sql = 'ALTER TABLE DONORAPPOINTMENTS DROP CONSTRAINT ' + QUOTENAME(kc.name)
FROM sys.key_constraints kc
JOIN sys.index_columns ic ON ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
JOIN sys.columns c        ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE kc.parent_object_id = OBJECT_ID('DONORAPPOINTMENTS') AND kc.type = 'UQ' AND c.name = 'Email';
IF @sql IS NOT NULL EXEC(@sql);
GO
