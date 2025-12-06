-- Check total engineers
SELECT COUNT(*) as total_count FROM dcms.engineers WHERE is_active = true;

-- Check responsible engineers
SELECT COUNT(*) as responsible_count FROM dcms.engineers WHERE is_responsible_engineer = true;

-- Check non-responsible engineers  
SELECT COUNT(*) as non_responsible_count FROM dcms.engineers WHERE is_responsible_engineer = false;

-- Show first 10 engineers
SELECT id, full_name, is_responsible_engineer 
FROM dcms.engineers 
WHERE is_active = true
ORDER BY is_responsible_engineer DESC, full_name
LIMIT 20;
