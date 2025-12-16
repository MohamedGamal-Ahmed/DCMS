-- Password: "123456"
-- Hash: "jZae727K08KaOmKSgOaGzww/XVqGr/PKEgIMkjrcbJI="
UPDATE dcms.users 
SET password_hash = 'jZae727K08KaOmKSgOaGzww/XVqGr/PKEgIMkjrcbJI=' 
WHERE role = 'admin';
