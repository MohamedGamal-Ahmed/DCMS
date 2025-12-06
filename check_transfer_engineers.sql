-- Verify all engineers are in database
SELECT COUNT(*) as total FROM dcms.engineers WHERE is_active = true;

-- Show engineers with is_responsible_engineer = false (should be 85+)
SELECT id, full_name, is_responsible_engineer 
FROM dcms.engineers 
WHERE is_active = true AND is_responsible_engineer = false
ORDER BY full_name
LIMIT 10;
