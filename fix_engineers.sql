-- Add is_responsible_engineer column
ALTER TABLE dcms.engineers 
ADD COLUMN IF NOT EXISTS is_responsible_engineer BOOLEAN DEFAULT false;

-- Update the 5 responsible engineers with English names
UPDATE dcms.engineers 
SET full_name = 'Eng. Azza', is_responsible_engineer = true 
WHERE full_name LIKE '%عزة%' OR full_name LIKE '%Azza%';

UPDATE dcms.engineers 
SET full_name = 'Eng. Nada', is_responsible_engineer = true 
WHERE full_name LIKE '%ندي%' OR full_name LIKE '%Nada%';

UPDATE dcms.engineers 
SET full_name = 'Eng. Engy', is_responsible_engineer = true 
WHERE full_name LIKE '%انجي%' OR full_name LIKE '%Engy%';

UPDATE dcms.engineers 
SET full_name = 'Eng. Karam', is_responsible_engineer = true 
WHERE full_name LIKE '%كرم%' OR full_name LIKE '%Karam%';

UPDATE dcms.engineers 
SET full_name = 'Eng. Hadeer', is_responsible_engineer = true 
WHERE full_name LIKE '%هدير%' OR full_name LIKE '%Hadeer%';

-- Verify the changes
SELECT id, full_name, is_responsible_engineer 
FROM dcms.engineers 
WHERE is_responsible_engineer = true;
