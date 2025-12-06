-- Check if column exists
SELECT column_name, data_type 
FROM information_schema.columns 
WHERE table_schema = 'dcms' 
  AND table_name = 'engineers' 
  AND column_name = 'is_responsible_engineer';

-- Check responsible engineers
SELECT id, full_name, is_responsible_engineer 
FROM dcms.engineers 
WHERE is_responsible_engineer = true;

-- Check all engineers count
SELECT COUNT(*) as total_engineers FROM dcms.engineers;
