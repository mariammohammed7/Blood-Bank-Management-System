-- name: Auth_GetByUsername
-- Purpose: find an account at login (the app then checks the password hash).
SELECT Account_ID, Username, Password_Hash, Role, Is_Active,
       Manager_ID, Employee_ID, Doctor_ID, Hospital_ID, Donor_ID
FROM USER_ACCOUNTS
WHERE Username = @username;

-- name: Auth_GetHash
-- Purpose: read the stored hash so the current password can be verified before changing it.
SELECT Password_Hash FROM USER_ACCOUNTS WHERE Account_ID = @id;

-- name: Auth_CountAccounts
-- Purpose: detect an empty accounts table so the first admin can be created.
SELECT COUNT(*) FROM USER_ACCOUNTS;

-- name: Auth_FirstManager
-- Purpose: the manager the very first admin account is linked to.
SELECT TOP 1 Manager_ID FROM BANKMANAGERS ORDER BY Manager_ID;

-- name: Auth_BankOfManager
-- Purpose: which blood bank a manager works in.
SELECT BloodBank_ID FROM BANKMANAGERS WHERE Manager_ID = @id;

-- name: Auth_BankOfEmployee
-- Purpose: employees belong to a bank through their manager (EMPLOYEES -> BANKMANAGERS).
SELECT m.BloodBank_ID
FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID
WHERE e.Employee_ID = @id;

-- name: Auth_BankOfDoctor
-- Purpose: doctors belong to a bank through their manager.
SELECT m.BloodBank_ID
FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID
WHERE d.Doctor_ID = @id;

-- name: Auth_NextDonorId
-- Purpose: donors have no table, so a new donor gets the next free donor number.
SELECT ISNULL(MAX(x.id), 0) + 1
FROM (SELECT donor_id AS id FROM DONORAPPOINTMENTS
      UNION ALL SELECT donor_id FROM BLOODBAGS
      UNION ALL SELECT Donor_ID FROM USER_ACCOUNTS WHERE Donor_ID IS NOT NULL) x;

-- name: Acct_Insert
-- Purpose: create an account; exactly one of the five link parameters is not NULL.
INSERT INTO USER_ACCOUNTS (Username, Password_Hash, Role, Manager_ID, Employee_ID, Doctor_ID, Hospital_ID, Donor_ID)
OUTPUT INSERTED.Account_ID
VALUES (@username, @hash, @role, @manager_id, @employee_id, @doctor_id, @hospital_id, @donor_id);

-- name: Acct_List
-- Purpose: account list for the admin, with a readable name for the linked person.
--          Pass @id to get one account (used for the logged-in user's display name).
SELECT a.Account_ID, a.Username, a.Role, a.Is_Active, a.Created_At,
       COALESCE(m.F_name + ' ' + m.L_name, e.F_name + ' ' + e.L_name, d.F_name + ' ' + d.L_name,
                h.hospital_name, dn.nm, 'Donor #' + CAST(a.Donor_ID AS VARCHAR(10))) AS linked_to
FROM USER_ACCOUNTS a
LEFT JOIN BANKMANAGERS m ON m.Manager_ID  = a.Manager_ID
LEFT JOIN EMPLOYEES    e ON e.Employee_ID = a.Employee_ID
LEFT JOIN DOCTORS      d ON d.Doctor_ID   = a.Doctor_ID
LEFT JOIN HOSPITAL     h ON h.hospital_id = a.Hospital_ID
OUTER APPLY (SELECT TOP 1 F_name + ' ' + L_name AS nm FROM DONORAPPOINTMENTS x
             WHERE x.donor_id = a.Donor_ID ORDER BY x.appointment_id DESC) dn
WHERE (@id IS NULL OR a.Account_ID = @id)
ORDER BY a.Role, a.Username;

-- name: Acct_UpdatePassword
-- Purpose: change password (stores the new hash).
UPDATE USER_ACCOUNTS SET Password_Hash = @hash WHERE Account_ID = @id;

-- name: Acct_SetActive
-- Purpose: enable / disable a login without deleting it.
UPDATE USER_ACCOUNTS SET Is_Active = @active WHERE Account_ID = @id;

-- name: Acct_Delete
-- Purpose: remove an account.
DELETE FROM USER_ACCOUNTS WHERE Account_ID = @id;

-- name: Emp_DeleteAccount
DELETE FROM USER_ACCOUNTS WHERE Employee_ID = @id;
-- name: Doc_DeleteAccount
DELETE FROM USER_ACCOUNTS WHERE Doctor_ID = @id;
-- name: Mgr_DeleteAccount
DELETE FROM USER_ACCOUNTS WHERE Manager_ID = @id;
-- name: Hosp_DeleteAccount
DELETE FROM USER_ACCOUNTS WHERE Hospital_ID = @id;


/* ############################ 2. LOOKUPS (dropdowns) ############################ */

-- name: Lookup_Banks
SELECT BloodBank_ID AS id, 'Bank #' + CAST(BloodBank_ID AS VARCHAR(10)) + ' - ' + BloodBank_Email AS label
FROM BLOODBANK ORDER BY BloodBank_ID;

-- name: Lookup_Managers
SELECT Manager_ID AS id, F_name + ' ' + L_name + ' (Bank #' + CAST(BloodBank_ID AS VARCHAR(10)) + ')' AS label
FROM BANKMANAGERS ORDER BY F_name;

-- name: Lookup_Hospitals
SELECT hospital_id AS id, hospital_name AS label FROM HOSPITAL ORDER BY hospital_name;

-- name: Lookup_Suppliers
SELECT supplier_id AS id, supplier_name AS label FROM SUPPLIERS ORDER BY supplier_name;

-- name: Lookup_Categories
SELECT DISTINCT category AS id, category AS label FROM MEDICALSUPPLIES ORDER BY category;

-- name: Link_Managers
-- Purpose: managers that do not have a login yet (for creating Admin accounts).
SELECT m.Manager_ID AS id, m.F_name + ' ' + m.L_name + ' - ' + m.Job_Title AS label
FROM BANKMANAGERS m
WHERE NOT EXISTS (SELECT 1 FROM USER_ACCOUNTS a WHERE a.Manager_ID = m.Manager_ID) ORDER BY m.F_name;

-- name: Link_Employees
SELECT e.Employee_ID AS id, e.F_name + ' ' + e.L_name + ' - ' + e.Job_Title AS label
FROM EMPLOYEES e
WHERE NOT EXISTS (SELECT 1 FROM USER_ACCOUNTS a WHERE a.Employee_ID = e.Employee_ID) ORDER BY e.F_name;

-- name: Link_Doctors
SELECT d.Doctor_ID AS id, 'Dr. ' + d.F_name + ' ' + d.L_name AS label
FROM DOCTORS d
WHERE NOT EXISTS (SELECT 1 FROM USER_ACCOUNTS a WHERE a.Doctor_ID = d.Doctor_ID) ORDER BY d.F_name;

-- name: Link_Hospitals
SELECT h.hospital_id AS id, h.hospital_name AS label
FROM HOSPITAL h
WHERE NOT EXISTS (SELECT 1 FROM USER_ACCOUNTS a WHERE a.Hospital_ID = h.hospital_id) ORDER BY h.hospital_name;

-- name: Link_Donors
-- Purpose: donors found in appointment records that do not have a login yet.
SELECT x.donor_id AS id, x.F_name + ' ' + x.L_name + ' (donor #' + CAST(x.donor_id AS VARCHAR(10)) + ')' AS label
FROM (SELECT donor_id, F_name, L_name,
             ROW_NUMBER() OVER (PARTITION BY donor_id ORDER BY appointment_id DESC) AS rn
      FROM DONORAPPOINTMENTS) x
WHERE x.rn = 1 AND NOT EXISTS (SELECT 1 FROM USER_ACCOUNTS a WHERE a.Donor_ID = x.donor_id)
ORDER BY x.donor_id;


/* ############################ 3. DASHBOARDS ############################ */

-- name: Dash_Overview
-- Purpose: headline numbers. @bank = NULL gives the whole network, otherwise one bank.
--          @low = supplies below this quantity count as "low stock".
SELECT
 (SELECT COUNT(*) FROM BANKMANAGERS WHERE @bank IS NULL OR BloodBank_ID = @bank) AS managers,
 (SELECT COUNT(*) FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID
   WHERE @bank IS NULL OR m.BloodBank_ID = @bank) AS employees,
 (SELECT COUNT(*) FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID
   WHERE @bank IS NULL OR m.BloodBank_ID = @bank) AS doctors,
 (SELECT COUNT(*) FROM PATIENT WHERE @bank IS NULL OR BloodBank_ID = @bank) AS patients,
 (SELECT COUNT(DISTINCT donor_id) FROM DONORAPPOINTMENTS WHERE @bank IS NULL OR bank_id = @bank) AS donors,
 (SELECT COUNT(*) FROM HOSPITAL) AS hospitals,
 (SELECT COUNT(*) FROM BLOODBAGS WHERE availability = 'Available' AND testing = 'Passed'
    AND expiry_date >= CAST(GETDATE() AS DATE) AND (@bank IS NULL OR bank_id = @bank)) AS available_bags,
 (SELECT ISNULL(SUM(volume), 0) FROM BLOODBAGS WHERE availability = 'Available' AND testing = 'Passed'
    AND expiry_date >= CAST(GETDATE() AS DATE) AND (@bank IS NULL OR bank_id = @bank)) AS available_volume_ml,
 (SELECT COUNT(*) FROM BLOODBAGS WHERE testing = 'Pending' AND (@bank IS NULL OR bank_id = @bank)) AS bags_awaiting_test,
 (SELECT COUNT(*) FROM BLOODBAGS WHERE availability = 'Available'
    AND expiry_date BETWEEN CAST(GETDATE() AS DATE) AND DATEADD(DAY, 7, CAST(GETDATE() AS DATE))
    AND (@bank IS NULL OR bank_id = @bank)) AS bags_expiring_in_7_days,
 (SELECT COUNT(*) FROM REQUEST WHERE @bank IS NULL OR bank_id = @bank) AS open_requests,
 (SELECT COUNT(*) FROM DONORAPPOINTMENTS WHERE status = 'Scheduled' AND (@bank IS NULL OR bank_id = @bank)) AS scheduled_appointments,
 (SELECT COUNT(*) FROM CAMPAIGN WHERE state = 'Active' AND (@bank IS NULL OR BloodBank_ID = @bank)) AS active_campaigns,
 (SELECT COUNT(*) FROM MACHINE WHERE status <> 'Working' AND (@bank IS NULL OR bank_id = @bank)) AS machines_not_working,
 (SELECT COUNT(*) FROM MEDICALSUPPLIES WHERE quantity < @low AND (@bank IS NULL OR bank_id = @bank)) AS low_stock_supplies;

-- name: Stock_ByType
-- Purpose: usable stock per blood type (all 8 types shown, even when 0).
--          Usable = tested 'Passed', 'Available' and not expired.
SELECT t.blood_type, COUNT(b.bag_id) AS bags, ISNULL(SUM(b.volume), 0) AS volume_ml
FROM (VALUES ('A+',1),('A-',2),('B+',3),('B-',4),('AB+',5),('AB-',6),('O+',7),('O-',8)) t(blood_type, sort_no)
LEFT JOIN BLOODBAGS b ON b.blood_type = t.blood_type AND b.availability = 'Available'
     AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE)
     AND (@bank IS NULL OR b.bank_id = @bank)
GROUP BY t.blood_type, t.sort_no
ORDER BY t.sort_no;

-- name: Stock_ByBank
-- Purpose: where each blood type can be found (shown to hospitals when they request blood).
SELECT b.bank_id, bk.BloodBank_Email AS bank_email, b.blood_type, COUNT(*) AS bags, SUM(b.volume) AS volume_ml
FROM BLOODBAGS b JOIN BLOODBANK bk ON bk.BloodBank_ID = b.bank_id
WHERE b.availability = 'Available' AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE)
  AND (@type IS NULL OR b.blood_type = @type)
GROUP BY b.bank_id, bk.BloodBank_Email, b.blood_type
ORDER BY b.blood_type, SUM(b.volume) DESC;


/* ############################ 4. BLOOD BAGS ############################ */

-- name: Bag_List
-- Purpose: blood bag inventory with filters, bank and donor name.
SELECT b.bag_id, b.bank_id, b.donor_id,
       (SELECT TOP 1 x.F_name + ' ' + x.L_name FROM DONORAPPOINTMENTS x
         WHERE x.donor_id = b.donor_id ORDER BY x.appointment_id DESC) AS donor_name,
       b.blood_type, b.receive_date, b.expiry_date, b.volume, b.testing, b.availability, b.cost,
       DATEDIFF(DAY, CAST(GETDATE() AS DATE), b.expiry_date) AS days_to_expiry
FROM BLOODBAGS b
WHERE (@bank IS NULL OR b.bank_id = @bank)
  AND (@type IS NULL OR b.blood_type = @type)
  AND (@availability IS NULL OR b.availability = @availability)
  AND (@testing IS NULL OR b.testing = @testing)
ORDER BY b.bag_id DESC;

-- name: Bag_Get
-- Purpose: one bag (used to check which bank it belongs to before changing it).
SELECT bag_id, bank_id, testing, availability FROM BLOODBAGS WHERE bag_id = @id;

-- name: Donor_Exists
-- Purpose: BLOODBAGS.donor_id has no foreign key, so the app checks the donor really exists.
SELECT COUNT(*) FROM DONORAPPOINTMENTS WHERE donor_id = @donor_id;

-- name: Bag_Insert
-- Purpose: register a new blood bag.
INSERT INTO BLOODBAGS (bank_id, donor_id, blood_type, receive_date, expiry_date, volume, testing, availability, cost)
OUTPUT INSERTED.bag_id
VALUES (@bank_id, @donor_id, @blood_type, @receive_date, @expiry_date, @volume, @testing, @availability, @cost);

-- name: Bag_Update
-- Purpose: edit a bag.
UPDATE BLOODBAGS
SET bank_id = @bank_id, donor_id = @donor_id, blood_type = @blood_type, receive_date = @receive_date,
    expiry_date = @expiry_date, volume = @volume, testing = @testing, availability = @availability, cost = @cost
WHERE bag_id = @id;

-- name: Bag_Delete
DELETE FROM BLOODBAGS WHERE bag_id = @id;

-- name: Bag_PendingTests
-- Purpose: the doctor's queue - bags whose lab test is still 'Pending' (oldest first).
SELECT b.bag_id, b.bank_id, b.donor_id, b.blood_type, b.receive_date, b.expiry_date, b.volume, b.testing
FROM BLOODBAGS b
WHERE b.testing = 'Pending' AND (@bank IS NULL OR b.bank_id = @bank)
ORDER BY b.receive_date, b.bag_id;

-- name: Bag_SetTesting
-- Purpose: record a test result. Passed -> Available; Failed -> Unavailable.
--          Bags already Used or Expired are never changed.
UPDATE BLOODBAGS
SET testing = @testing,
    availability = CASE WHEN @testing = 'Passed' THEN 'Available'
                        WHEN @testing = 'Failed' THEN 'Unavailable'
                        ELSE availability END
WHERE bag_id = @id AND availability NOT IN ('Used', 'Expired');

-- name: Bag_MarkExpired
-- Purpose: flag every bag whose expiry date has passed.
UPDATE BLOODBAGS
SET availability = 'Expired'
WHERE expiry_date < CAST(GETDATE() AS DATE)
  AND availability IN ('Available', 'Unavailable')
  AND (@bank IS NULL OR bank_id = @bank);

-- name: Bag_ByDonor
-- Purpose: a donor's donation history.
SELECT b.bag_id, b.bank_id, b.blood_type, b.receive_date, b.volume, b.testing, b.availability
FROM BLOODBAGS b WHERE b.donor_id = @donor ORDER BY b.receive_date DESC;


/* ############################ 5. DONOR APPOINTMENTS ############################ */

-- name: Appt_List
-- Purpose: appointments for staff (filters) or for one donor (@donor). Phones are joined into one text.
SELECT a.donor_id, a.appointment_id, a.F_name + ' ' + a.L_name AS donor_name,
       a.F_name, a.M_name, a.L_name, a.date_of_birth, a.Gender, a.weight, a.Email, a.blood_type,
       a.bank_id, a.appointment_date, a.appointment_time, a.status,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM DONORAPPOINTMENT_PHONE p
         WHERE p.donor_id = a.donor_id AND p.appointment_id = a.appointment_id) AS phones
FROM DONORAPPOINTMENTS a
WHERE (@bank IS NULL OR a.bank_id = @bank)
  AND (@status IS NULL OR a.status = @status)
  AND (@donor IS NULL OR a.donor_id = @donor)
  AND (@date IS NULL OR a.appointment_date = @date)
ORDER BY a.appointment_date DESC, a.appointment_time;

-- name: Appt_One
-- Purpose: read one appointment (checks owner/bank and current status).
SELECT donor_id, appointment_id, bank_id, blood_type, status, appointment_date
FROM DONORAPPOINTMENTS WHERE donor_id = @donor AND appointment_id = @appt;

-- name: Appt_NextId
-- Purpose: appointment numbers count up per donor (the primary key is donor_id + appointment_id).
SELECT ISNULL(MAX(appointment_id), 0) + 1 FROM DONORAPPOINTMENTS WHERE donor_id = @donor;

-- name: Appt_CountScheduled
-- Purpose: a donor may only hold one 'Scheduled' appointment at a time.
SELECT COUNT(*) FROM DONORAPPOINTMENTS WHERE donor_id = @donor AND status = 'Scheduled';

-- name: Appt_SlotCount
-- Purpose: stop a time slot at a bank being overbooked.
SELECT COUNT(*) FROM DONORAPPOINTMENTS
WHERE bank_id = @bank AND appointment_date = @date AND appointment_time = @time AND status = 'Scheduled';

-- name: Appt_LastProfile
-- Purpose: pre-fill the booking form with the donor's details from their latest appointment.
SELECT TOP 1 F_name, M_name, L_name, date_of_birth, Gender, weight, Email, blood_type, bank_id
FROM DONORAPPOINTMENTS WHERE donor_id = @donor ORDER BY appointment_id DESC;

-- name: Appt_Insert
-- Purpose: book an appointment.
INSERT INTO DONORAPPOINTMENTS (donor_id, appointment_id, F_name, M_name, L_name, date_of_birth, Gender, weight,
                               Email, blood_type, bank_id, appointment_date, appointment_time, status)
VALUES (@donor, @appt, @f_name, @m_name, @l_name, @date_of_birth, @gender, @weight,
        @email, @blood_type, @bank_id, @appointment_date, @appointment_time, 'Scheduled');

-- name: ApptPhone_Insert
INSERT INTO DONORAPPOINTMENT_PHONE (donor_id, appointment_id, Phone_Number) VALUES (@donor, @appt, @phone);

-- name: Appt_Reschedule
-- Purpose: move a scheduled appointment to a new date/time.
UPDATE DONORAPPOINTMENTS SET appointment_date = @date, appointment_time = @time
WHERE donor_id = @donor AND appointment_id = @appt AND status = 'Scheduled';

-- name: Appt_SetStatus
-- Purpose: complete / cancel / mark no-show. Only a 'Scheduled' appointment can change.
UPDATE DONORAPPOINTMENTS SET status = @status
WHERE donor_id = @donor AND appointment_id = @appt AND status = 'Scheduled';

-- name: Appt_CreateBag
-- Purpose: when a donation is completed, register its blood bag (starts 'Pending' test, 42-day life).
INSERT INTO BLOODBAGS (bank_id, donor_id, blood_type, receive_date, expiry_date, volume, testing, availability, cost)
SELECT bank_id, donor_id, blood_type, CAST(GETDATE() AS DATE), DATEADD(DAY, 42, CAST(GETDATE() AS DATE)),
       @volume, 'Pending', 'Unavailable', @cost
FROM DONORAPPOINTMENTS WHERE donor_id = @donor AND appointment_id = @appt;

-- name: Appt_Delete
DELETE FROM DONORAPPOINTMENTS WHERE donor_id = @donor AND appointment_id = @appt;


/* ############################ 6. HOSPITAL REQUESTS ############################ */

-- name: Req_List
-- Purpose: requests, plus how much usable blood of that type the chosen bank holds right now.
SELECT r.request_id, r.hospital_id, h.hospital_name, r.bank_id, r.blood_type, r.volume,
       s.available_volume_ml,
       CASE WHEN s.available_volume_ml >= r.volume THEN 1 ELSE 0 END AS can_fulfill
FROM REQUEST r
JOIN HOSPITAL h ON h.hospital_id = r.hospital_id
CROSS APPLY (SELECT ISNULL(SUM(b.volume), 0) AS available_volume_ml
             FROM BLOODBAGS b
             WHERE b.bank_id = r.bank_id AND b.blood_type = r.blood_type AND b.availability = 'Available'
               AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE)) s
WHERE (@bank IS NULL OR r.bank_id = @bank)
  AND (@hospital IS NULL OR r.hospital_id = @hospital)
  AND (@type IS NULL OR r.blood_type = @type)
ORDER BY r.request_id DESC;

-- name: Req_Get
SELECT request_id, hospital_id, bank_id, blood_type, volume FROM REQUEST WHERE request_id = @id;

-- name: Req_Insert
-- Purpose: a hospital asks a bank for blood.
INSERT INTO REQUEST (blood_type, volume, hospital_id, bank_id)
OUTPUT INSERTED.request_id
VALUES (@blood_type, @volume, @hospital_id, @bank_id);

-- name: Req_Update
-- Purpose: change a request. @hospital_id restricts it to the owner (NULL = staff).
UPDATE REQUEST SET blood_type = @blood_type, volume = @volume, bank_id = @bank_id
WHERE request_id = @id AND (@hospital_id IS NULL OR hospital_id = @hospital_id);

-- name: Req_Delete
-- Purpose: cancel a request (@hospital_id restricts it to the owner; NULL = staff).
DELETE FROM REQUEST WHERE request_id = @id AND (@hospital_id IS NULL OR hospital_id = @hospital_id);

-- name: Req_AvailableVolume
-- Purpose: usable millilitres of one blood type at one bank.
SELECT ISNULL(SUM(volume), 0) FROM BLOODBAGS
WHERE bank_id = @bank AND blood_type = @type AND availability = 'Available'
  AND testing = 'Passed' AND expiry_date >= CAST(GETDATE() AS DATE);

-- name: Req_UseBags
-- Purpose: fulfil a request - mark bags 'Used', soonest-expiring first, until the volume is covered.
--          (running total BEFORE a bag < requested volume => the bag is still needed)
WITH candidates AS (
    SELECT bag_id,
           SUM(volume) OVER (ORDER BY expiry_date, bag_id ROWS UNBOUNDED PRECEDING) - volume AS running_before
    FROM BLOODBAGS
    WHERE bank_id = @bank AND blood_type = @type AND availability = 'Available'
      AND testing = 'Passed' AND expiry_date >= CAST(GETDATE() AS DATE)
)
UPDATE b SET b.availability = 'Used'
FROM BLOODBAGS b JOIN candidates c ON c.bag_id = b.bag_id
WHERE c.running_before < @volume;


/* ############################ 7. PATIENTS ############################ */

-- name: Patient_List
SELECT p.Patient_ID, p.F_name, p.M_name, p.L_name, p.F_name + ' ' + p.L_name AS full_name,
       p.Date_Of_Birth, p.Gender, p.weight, p.Email, p.city, p.area, p.zip_code, p.allergy_test, p.BloodBank_ID,
       (SELECT STRING_AGG(x.Phone_Number, ', ') FROM PATIENT_PHONE_NUMBER x WHERE x.Patient_ID = p.Patient_ID) AS phones
FROM PATIENT p
WHERE (@bank IS NULL OR p.BloodBank_ID = @bank)
  AND (@search IS NULL OR p.F_name + ' ' + p.L_name LIKE '%' + @search + '%' OR p.Email LIKE '%' + @search + '%')
ORDER BY p.Patient_ID DESC;

-- name: Patient_Bank
SELECT BloodBank_ID FROM PATIENT WHERE Patient_ID = @id;

-- name: Patient_Insert
INSERT INTO PATIENT (F_name, M_name, L_name, Date_Of_Birth, Gender, weight, Email, city, area, zip_code, allergy_test, BloodBank_ID)
OUTPUT INSERTED.Patient_ID
VALUES (@f_name, @m_name, @l_name, @date_of_birth, @gender, @weight, @email, @city, @area, @zip_code, @allergy_test, @bloodbank_id);

-- name: Patient_Update
UPDATE PATIENT
SET F_name = @f_name, M_name = @m_name, L_name = @l_name, Date_Of_Birth = @date_of_birth, Gender = @gender,
    weight = @weight, Email = @email, city = @city, area = @area, zip_code = @zip_code,
    allergy_test = @allergy_test, BloodBank_ID = @bloodbank_id
WHERE Patient_ID = @id;

-- name: Patient_Delete
DELETE FROM PATIENT WHERE Patient_ID = @id;

-- name: Patient_Phones_Delete
DELETE FROM PATIENT_PHONE_NUMBER WHERE Patient_ID = @id;
-- name: Patient_Phones_Insert
INSERT INTO PATIENT_PHONE_NUMBER (Patient_ID, Phone_Number) VALUES (@id, @value);


/* ############################ 8. STAFF ############################ */
/* Employees (Emp_), Doctors (Doc_) and Managers (Mgr_) share the same layout.
   Bank of an employee/doctor = the bank of their manager.                      */

-- name: Emp_List
SELECT e.Employee_ID AS id, e.F_name, e.M_name, e.L_name, e.F_name + ' ' + e.L_name AS full_name,
       e.Date_Of_Birth, e.Gender, e.Email, e.city, e.area, e.zip_code, e.Salary, e.Experience_Years,
       e.Working_Hours, e.Job_Title, e.Manager_ID, m.BloodBank_ID AS bank_id,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM EMPPHONE_NUMBER p WHERE p.Employee_ID = e.Employee_ID) AS phones,
       (SELECT STRING_AGG(w.Working_Days, ', ') FROM EMPWORKING_DAYS w WHERE w.Employee_ID = e.Employee_ID) AS working_days
FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID
WHERE (@bank IS NULL OR m.BloodBank_ID = @bank)
  AND (@search IS NULL OR e.F_name + ' ' + e.L_name LIKE '%' + @search + '%' OR e.Email LIKE '%' + @search + '%')
ORDER BY e.Employee_ID;

-- name: Emp_Insert
INSERT INTO EMPLOYEES (F_name, M_name, L_name, Date_Of_Birth, Gender, Email, city, area, zip_code, Salary, Experience_Years, Working_Hours, Job_Title, Manager_ID)
OUTPUT INSERTED.Employee_ID
VALUES (@f_name, @m_name, @l_name, @date_of_birth, @gender, @email, @city, @area, @zip_code, @salary, @experience_years, @working_hours, @job_title, @manager_id);

-- name: Emp_Update
UPDATE EMPLOYEES
SET F_name = @f_name, M_name = @m_name, L_name = @l_name, Date_Of_Birth = @date_of_birth, Gender = @gender, Email = @email,
    city = @city, area = @area, zip_code = @zip_code, Salary = @salary, Experience_Years = @experience_years,
    Working_Hours = @working_hours, Job_Title = @job_title, Manager_ID = @manager_id
WHERE Employee_ID = @id;

-- name: Emp_Delete
DELETE FROM EMPLOYEES WHERE Employee_ID = @id;
-- name: Emp_Phones_Delete
DELETE FROM EMPPHONE_NUMBER WHERE Employee_ID = @id;
-- name: Emp_Phones_Insert
INSERT INTO EMPPHONE_NUMBER (Employee_ID, Phone_Number) VALUES (@id, @value);
-- name: Emp_Days_Delete
DELETE FROM EMPWORKING_DAYS WHERE Employee_ID = @id;
-- name: Emp_Days_Insert
INSERT INTO EMPWORKING_DAYS (Employee_ID, Working_Days) VALUES (@id, @value);

-- name: Doc_List
SELECT d.Doctor_ID AS id, d.F_name, d.M_name, d.L_name, d.F_name + ' ' + d.L_name AS full_name,
       d.Date_Of_Birth, d.Gender, d.Email, d.city, d.area, d.zip_code, d.Salary, d.Experience_Years,
       d.Working_Hours, d.Manager_ID, m.BloodBank_ID AS bank_id,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM DOCPHONE_NUMBER p WHERE p.Doctor_ID = d.Doctor_ID) AS phones,
       (SELECT STRING_AGG(w.Working_Days, ', ') FROM DOCWORKING_DAYS w WHERE w.Doctor_ID = d.Doctor_ID) AS working_days
FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID
WHERE (@bank IS NULL OR m.BloodBank_ID = @bank)
  AND (@search IS NULL OR d.F_name + ' ' + d.L_name LIKE '%' + @search + '%' OR d.Email LIKE '%' + @search + '%')
ORDER BY d.Doctor_ID;

-- name: Doc_Insert
INSERT INTO DOCTORS (F_name, M_name, L_name, Date_Of_Birth, Gender, Email, city, area, zip_code, Salary, Experience_Years, Working_Hours, Manager_ID)
OUTPUT INSERTED.Doctor_ID
VALUES (@f_name, @m_name, @l_name, @date_of_birth, @gender, @email, @city, @area, @zip_code, @salary, @experience_years, @working_hours, @manager_id);

-- name: Doc_Update
UPDATE DOCTORS
SET F_name = @f_name, M_name = @m_name, L_name = @l_name, Date_Of_Birth = @date_of_birth, Gender = @gender, Email = @email,
    city = @city, area = @area, zip_code = @zip_code, Salary = @salary, Experience_Years = @experience_years,
    Working_Hours = @working_hours, Manager_ID = @manager_id
WHERE Doctor_ID = @id;

-- name: Doc_Delete
DELETE FROM DOCTORS WHERE Doctor_ID = @id;
-- name: Doc_Phones_Delete
DELETE FROM DOCPHONE_NUMBER WHERE Doctor_ID = @id;
-- name: Doc_Phones_Insert
INSERT INTO DOCPHONE_NUMBER (Doctor_ID, Phone_Number) VALUES (@id, @value);
-- name: Doc_Days_Delete
DELETE FROM DOCWORKING_DAYS WHERE Doctor_ID = @id;
-- name: Doc_Days_Insert
INSERT INTO DOCWORKING_DAYS (Doctor_ID, Working_Days) VALUES (@id, @value);

-- name: Mgr_List
SELECT m.Manager_ID AS id, m.F_name, m.M_name, m.L_name, m.F_name + ' ' + m.L_name AS full_name,
       m.Date_Of_Birth, m.Gender, m.Email, m.city, m.area, m.zip_code, m.Salary, m.Experience_Years,
       m.Working_Hours, m.Job_Title, m.BloodBank_ID AS bank_id,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM MNGPHONE_NUMBER p WHERE p.Manager_ID = m.Manager_ID) AS phones,
       (SELECT STRING_AGG(w.Working_Days, ', ') FROM MNGWORKING_DAYS w WHERE w.Manager_ID = m.Manager_ID) AS working_days
FROM BANKMANAGERS m
WHERE (@bank IS NULL OR m.BloodBank_ID = @bank)
  AND (@search IS NULL OR m.F_name + ' ' + m.L_name LIKE '%' + @search + '%' OR m.Email LIKE '%' + @search + '%')
ORDER BY m.Manager_ID;

-- name: Mgr_Insert
INSERT INTO BANKMANAGERS (F_name, M_name, L_name, Date_Of_Birth, Gender, Email, city, area, zip_code, Salary, Experience_Years, Working_Hours, Job_Title, BloodBank_ID)
OUTPUT INSERTED.Manager_ID
VALUES (@f_name, @m_name, @l_name, @date_of_birth, @gender, @email, @city, @area, @zip_code, @salary, @experience_years, @working_hours, @job_title, @bank_id);

-- name: Mgr_Update
UPDATE BANKMANAGERS
SET F_name = @f_name, M_name = @m_name, L_name = @l_name, Date_Of_Birth = @date_of_birth, Gender = @gender, Email = @email,
    city = @city, area = @area, zip_code = @zip_code, Salary = @salary, Experience_Years = @experience_years,
    Working_Hours = @working_hours, Job_Title = @job_title, BloodBank_ID = @bank_id
WHERE Manager_ID = @id;

-- name: Mgr_Delete
DELETE FROM BANKMANAGERS WHERE Manager_ID = @id;
-- name: Mgr_Phones_Delete
DELETE FROM MNGPHONE_NUMBER WHERE Manager_ID = @id;
-- name: Mgr_Phones_Insert
INSERT INTO MNGPHONE_NUMBER (Manager_ID, Phone_Number) VALUES (@id, @value);
-- name: Mgr_Days_Delete
DELETE FROM MNGWORKING_DAYS WHERE Manager_ID = @id;
-- name: Mgr_Days_Insert
INSERT INTO MNGWORKING_DAYS (Manager_ID, Working_Days) VALUES (@id, @value);


/* ############################ 9. BLOOD BANKS & BRANCHES ############################ */

-- name: Bank_List
-- Purpose: every bank with its phones and head-counts.
SELECT b.BloodBank_ID AS id, b.BloodBank_Email AS email,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM BLOODBANK_PHONE_NUMBER p WHERE p.BloodBank_ID = b.BloodBank_ID) AS phones,
       (SELECT COUNT(*) FROM BRANCHES br WHERE br.BloodBank_ID = b.BloodBank_ID) AS branches,
       (SELECT COUNT(*) FROM BANKMANAGERS m WHERE m.BloodBank_ID = b.BloodBank_ID) AS managers,
       (SELECT COUNT(*) FROM BLOODBAGS g WHERE g.bank_id = b.BloodBank_ID AND g.availability = 'Available') AS available_bags
FROM BLOODBANK b ORDER BY b.BloodBank_ID;

-- name: Bank_Insert
INSERT INTO BLOODBANK (BloodBank_Email) OUTPUT INSERTED.BloodBank_ID VALUES (@email);
-- name: Bank_Update
UPDATE BLOODBANK SET BloodBank_Email = @email WHERE BloodBank_ID = @id;
-- name: Bank_Delete
DELETE FROM BLOODBANK WHERE BloodBank_ID = @id;
-- name: Bank_Phones_Delete
DELETE FROM BLOODBANK_PHONE_NUMBER WHERE BloodBank_ID = @id;
-- name: Bank_Phones_Insert
INSERT INTO BLOODBANK_PHONE_NUMBER (BloodBank_ID, Phone_Number) VALUES (@id, @value);

-- name: Branch_List
-- Purpose: branches of a bank with their locations and service areas.
SELECT br.BloodBank_ID, br.bank_id AS branch_no,
       (SELECT STRING_AGG(l.Location, '; ') FROM BRANCH_LOCATION l
         WHERE l.bank_id = br.bank_id AND l.BloodBank_ID = br.BloodBank_ID) AS locations,
       (SELECT STRING_AGG(s.service_area, '; ') FROM BRANCH_SERVICE_AREA s
         WHERE s.bank_id = br.bank_id AND s.BloodBank_ID = br.BloodBank_ID) AS service_areas
FROM BRANCHES br
WHERE (@bank IS NULL OR br.BloodBank_ID = @bank)
ORDER BY br.BloodBank_ID, br.bank_id;

-- name: Branch_NextNo
SELECT ISNULL(MAX(bank_id), 0) + 1 FROM BRANCHES WHERE BloodBank_ID = @bank;
-- name: Branch_Insert
INSERT INTO BRANCHES (bank_id, BloodBank_ID) VALUES (@branch_no, @bank);
-- name: Branch_Location_Insert
INSERT INTO BRANCH_LOCATION (bank_id, BloodBank_ID, Location) VALUES (@branch_no, @bank, @value);
-- name: Branch_Area_Insert
INSERT INTO BRANCH_SERVICE_AREA (bank_id, BloodBank_ID, service_area) VALUES (@branch_no, @bank, @value);
-- name: Branch_Delete
DELETE FROM BRANCHES WHERE bank_id = @branch_no AND BloodBank_ID = @bank;


/* ############################ 10. CAMPAIGNS ############################ */

-- name: Camp_List
SELECT c.Campaign_ID AS id, c.Campaign_Name, c.start_date, c.end_date, c.budget, c.target_location, c.state,
       c.BloodBank_ID AS bank_id, b.BloodBank_Email AS bank_email
FROM CAMPAIGN c JOIN BLOODBANK b ON b.BloodBank_ID = c.BloodBank_ID
WHERE (@bank IS NULL OR c.BloodBank_ID = @bank)
  AND (@state IS NULL OR c.state = @state)
ORDER BY c.start_date DESC;

-- name: Camp_Open
-- Purpose: campaigns donors can still join (Planned or Active).
SELECT c.Campaign_Name, c.start_date, c.end_date, c.target_location, c.state, b.BloodBank_Email AS bank_email
FROM CAMPAIGN c JOIN BLOODBANK b ON b.BloodBank_ID = c.BloodBank_ID
WHERE c.state IN ('Planned', 'Active') ORDER BY c.start_date;

-- name: Camp_Insert
INSERT INTO CAMPAIGN (Campaign_Name, start_date, end_date, budget, target_location, state, BloodBank_ID)
OUTPUT INSERTED.Campaign_ID
VALUES (@campaign_name, @start_date, @end_date, @budget, @target_location, @state, @bank_id);

-- name: Market_Insert
-- Purpose: the MARKET relationship links the campaign to the bank that markets it.
INSERT INTO MARKET (Campaign_ID, BloodBank_ID) VALUES (@id, @bank_id);

-- name: Camp_Update
UPDATE CAMPAIGN
SET Campaign_Name = @campaign_name, start_date = @start_date, end_date = @end_date, budget = @budget,
    target_location = @target_location, state = @state, BloodBank_ID = @bank_id
WHERE Campaign_ID = @id;

-- name: Market_Update
UPDATE MARKET SET BloodBank_ID = @bank_id WHERE Campaign_ID = @id;

-- name: Camp_Delete
DELETE FROM CAMPAIGN WHERE Campaign_ID = @id;

-- name: Camp_RefreshStates
-- Purpose: set Planned / Active / Completed from the dates (Cancelled campaigns are left alone).
UPDATE CAMPAIGN
SET state = CASE WHEN end_date < CAST(GETDATE() AS DATE) THEN 'Completed'
                 WHEN start_date <= CAST(GETDATE() AS DATE) THEN 'Active'
                 ELSE 'Planned' END
WHERE state IN ('Planned', 'Active', 'Completed');


/* ############################ 11. SUPPLIERS & MEDICAL SUPPLIES ############################ */

-- name: Sup_List
SELECT s.supplier_id AS id, s.supplier_name, s.Email, s.city, s.area, s.zip_code,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM SUPPLIERS_PHONE_NUMBER p WHERE p.supplier_id = s.supplier_id) AS phones,
       (SELECT COUNT(*) FROM MEDICALSUPPLIES m WHERE m.supplier_id = s.supplier_id) AS items_supplied
FROM SUPPLIERS s
WHERE @search IS NULL OR s.supplier_name LIKE '%' + @search + '%' OR s.city LIKE '%' + @search + '%'
ORDER BY s.supplier_name;

-- name: Sup_Insert
INSERT INTO SUPPLIERS (supplier_name, Email, city, area, zip_code) OUTPUT INSERTED.supplier_id
VALUES (@supplier_name, @email, @city, @area, @zip_code);
-- name: Sup_Update
UPDATE SUPPLIERS SET supplier_name = @supplier_name, Email = @email, city = @city, area = @area, zip_code = @zip_code
WHERE supplier_id = @id;
-- name: Sup_Delete
-- (the schema deletes the supplier's medical supplies with it - the screen warns about this)
DELETE FROM SUPPLIERS WHERE supplier_id = @id;
-- name: Sup_Phones_Delete
DELETE FROM SUPPLIERS_PHONE_NUMBER WHERE supplier_id = @id;
-- name: Sup_Phones_Insert
INSERT INTO SUPPLIERS_PHONE_NUMBER (supplier_id, Phone_Number) VALUES (@id, @value);

-- name: Supply_List
SELECT m.supplies_id AS id, m.supplies_name, m.category, m.quantity, m.cost, m.expiry_date,
       DATEDIFF(DAY, CAST(GETDATE() AS DATE), m.expiry_date) AS days_to_expiry,
       m.Email, m.city, m.area, m.zip_code, m.bank_id, m.supplier_id, s.supplier_name
FROM MEDICALSUPPLIES m JOIN SUPPLIERS s ON s.supplier_id = m.supplier_id
WHERE (@bank IS NULL OR m.bank_id = @bank)
  AND (@category IS NULL OR m.category = @category)
  AND (@search IS NULL OR m.supplies_name LIKE '%' + @search + '%')
ORDER BY m.supplies_name;

-- name: Supply_Bank
SELECT bank_id FROM MEDICALSUPPLIES WHERE supplies_id = @id;

-- name: Supply_Insert
INSERT INTO MEDICALSUPPLIES (supplies_name, Email, city, area, zip_code, cost, quantity, expiry_date, category, bank_id, supplier_id)
OUTPUT INSERTED.supplies_id
VALUES (@supplies_name, @email, @city, @area, @zip_code, @cost, @quantity, @expiry_date, @category, @bank_id, @supplier_id);

-- name: Supply_Update
UPDATE MEDICALSUPPLIES
SET supplies_name = @supplies_name, Email = @email, city = @city, area = @area, zip_code = @zip_code, cost = @cost,
    quantity = @quantity, expiry_date = @expiry_date, category = @category, bank_id = @bank_id, supplier_id = @supplier_id
WHERE supplies_id = @id;

-- name: Supply_Restock
-- Purpose: add received units to the stock.
UPDATE MEDICALSUPPLIES SET quantity = quantity + @qty WHERE supplies_id = @id;

-- name: Supply_Delete
DELETE FROM MEDICALSUPPLIES WHERE supplies_id = @id;


/* ############################ 12. MACHINES ############################ */

-- name: Mach_List
-- Purpose: machines; end_of_life assumes life_cycle is a number of YEARS (the sample data uses 7 and 10).
SELECT m.machine_id AS id, m.machine_name, m.model, m.purchase_date, m.purchase_cost, m.status, m.life_cycle,
       DATEADD(YEAR, m.life_cycle, m.purchase_date) AS end_of_life, m.bank_id
FROM MACHINE m
WHERE (@bank IS NULL OR m.bank_id = @bank) AND (@status IS NULL OR m.status = @status)
ORDER BY m.machine_id;

-- name: Mach_Bank
SELECT bank_id FROM MACHINE WHERE machine_id = @id;

-- name: Mach_Insert
INSERT INTO MACHINE (machine_name, model, purchase_date, purchase_cost, status, life_cycle, bank_id)
OUTPUT INSERTED.machine_id
VALUES (@machine_name, @model, @purchase_date, @purchase_cost, @status, @life_cycle, @bank_id);

-- name: Mach_Update
UPDATE MACHINE
SET machine_name = @machine_name, model = @model, purchase_date = @purchase_date, purchase_cost = @purchase_cost,
    status = @status, life_cycle = @life_cycle, bank_id = @bank_id
WHERE machine_id = @id;

-- name: Mach_SetStatus
UPDATE MACHINE SET status = @status WHERE machine_id = @id;

-- name: Mach_Delete
DELETE FROM MACHINE WHERE machine_id = @id;


/* ############################ 13. HOSPITALS ############################ */

-- name: Hosp_List
SELECT h.hospital_id AS id, h.hospital_name, h.Email, h.city, h.area, h.zip_code,
       (SELECT STRING_AGG(p.Phone_Number, ', ') FROM HOSPITAL_PHONE_NUMBER p WHERE p.hospital_id = h.hospital_id) AS phones,
       (SELECT COUNT(*) FROM REQUEST r WHERE r.hospital_id = h.hospital_id) AS open_requests
FROM HOSPITAL h
WHERE (@id IS NULL OR h.hospital_id = @id)
  AND (@search IS NULL OR h.hospital_name LIKE '%' + @search + '%' OR h.city LIKE '%' + @search + '%')
ORDER BY h.hospital_name;

-- name: Hosp_Insert
INSERT INTO HOSPITAL (hospital_name, Email, city, area, zip_code) OUTPUT INSERTED.hospital_id
VALUES (@hospital_name, @email, @city, @area, @zip_code);
-- name: Hosp_Update
UPDATE HOSPITAL SET hospital_name = @hospital_name, Email = @email, city = @city, area = @area, zip_code = @zip_code
WHERE hospital_id = @id;
-- name: Hosp_Delete
DELETE FROM HOSPITAL WHERE hospital_id = @id;
-- name: Hosp_Phones_Delete
DELETE FROM HOSPITAL_PHONE_NUMBER WHERE hospital_id = @id;
-- name: Hosp_Phones_Insert
INSERT INTO HOSPITAL_PHONE_NUMBER (hospital_id, Phone_Number) VALUES (@id, @value);


/* ############################ 14. FINANCIALS & REPORTS ############################ */
/* Assumptions (the schema stores no money amounts in FINANCIALS):
   - Salary is a MONTHLY salary.
   - "Blood bag value" = sum of BLOODBAGS.cost of bags received in that month.
   - Campaign budgets count in the month the campaign STARTS.
   - Machine purchases count in the month of purchase_date.                      */

-- name: Fin_List
-- Purpose: stored monthly report records (FINANCIALS + HAS) with figures calculated from the other tables.
SELECT f.Financial_ID AS id, f.BloodBank_ID AS bank_id, f.Report_Year, f.Report_Month,
       x.monthly_salaries, x.blood_bag_value, x.campaign_budgets, x.machine_purchases,
       x.monthly_salaries + x.campaign_budgets + x.machine_purchases AS total_outlays
FROM FINANCIALS f
JOIN HAS h ON h.Financial_ID = f.Financial_ID AND h.BloodBank_ID = f.BloodBank_ID
CROSS APPLY (SELECT
   (SELECT ISNULL(SUM(Salary), 0) FROM BANKMANAGERS WHERE BloodBank_ID = f.BloodBank_ID)
 + (SELECT ISNULL(SUM(e.Salary), 0) FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID WHERE m.BloodBank_ID = f.BloodBank_ID)
 + (SELECT ISNULL(SUM(d.Salary), 0) FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID WHERE m.BloodBank_ID = f.BloodBank_ID) AS monthly_salaries,
   (SELECT ISNULL(SUM(cost), 0) FROM BLOODBAGS WHERE bank_id = f.BloodBank_ID
      AND YEAR(receive_date) = f.Report_Year AND MONTH(receive_date) = f.Report_Month) AS blood_bag_value,
   (SELECT ISNULL(SUM(budget), 0) FROM CAMPAIGN WHERE BloodBank_ID = f.BloodBank_ID
      AND YEAR(start_date) = f.Report_Year AND MONTH(start_date) = f.Report_Month) AS campaign_budgets,
   (SELECT ISNULL(SUM(purchase_cost), 0) FROM MACHINE WHERE bank_id = f.BloodBank_ID
      AND YEAR(purchase_date) = f.Report_Year AND MONTH(purchase_date) = f.Report_Month) AS machine_purchases) x
WHERE (@bank IS NULL OR f.BloodBank_ID = @bank) AND (@year IS NULL OR f.Report_Year = @year)
ORDER BY f.Report_Year DESC, f.Report_Month DESC, f.BloodBank_ID;

-- name: Fin_Insert
INSERT INTO FINANCIALS (Report_Month, Report_Year, BloodBank_ID) OUTPUT INSERTED.Financial_ID
VALUES (@month, @year, @bank);
-- name: Has_Insert
INSERT INTO HAS (Financial_ID, BloodBank_ID) VALUES (@fid, @bank);
-- name: Has_Delete
DELETE FROM HAS WHERE Financial_ID = @id;
-- name: Fin_Delete
DELETE FROM FINANCIALS WHERE Financial_ID = @id;

-- ---------- Statistical reports ----------

-- name: Rep_DonationsByMonth
-- Purpose: bags collected and volume per month.
SELECT YEAR(receive_date) AS year, MONTH(receive_date) AS month, COUNT(*) AS bags,
       SUM(volume) AS total_volume_ml, SUM(cost) AS total_value
FROM BLOODBAGS
WHERE @bank IS NULL OR bank_id = @bank
GROUP BY YEAR(receive_date), MONTH(receive_date)
ORDER BY year DESC, month DESC;

-- name: Rep_StockByBankAndType
-- Purpose: usable stock for every bank and blood type.
SELECT b.bank_id, b.blood_type, COUNT(*) AS bags, SUM(b.volume) AS volume_ml
FROM BLOODBAGS b
WHERE b.availability = 'Available' AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE)
  AND (@bank IS NULL OR b.bank_id = @bank)
GROUP BY b.bank_id, b.blood_type
ORDER BY b.bank_id, b.blood_type;

-- name: Rep_BagStatus
-- Purpose: how many bags are in each testing/availability state.
SELECT testing, availability, COUNT(*) AS bags, SUM(volume) AS volume_ml
FROM BLOODBAGS WHERE @bank IS NULL OR bank_id = @bank
GROUP BY testing, availability ORDER BY testing, availability;

-- name: Rep_AppointmentsByStatus
SELECT bank_id, status, COUNT(*) AS appointments
FROM DONORAPPOINTMENTS WHERE @bank IS NULL OR bank_id = @bank
GROUP BY bank_id, status ORDER BY bank_id, status;

-- name: Rep_TopDonors
-- Purpose: the 10 donors who gave the most blood (subquery picks the donor's latest name).
SELECT TOP 10 b.donor_id,
       (SELECT TOP 1 x.F_name + ' ' + x.L_name FROM DONORAPPOINTMENTS x WHERE x.donor_id = b.donor_id ORDER BY x.appointment_id DESC) AS donor_name,
       COUNT(*) AS donations, SUM(b.volume) AS total_volume_ml
FROM BLOODBAGS b
WHERE @bank IS NULL OR b.bank_id = @bank
GROUP BY b.donor_id
ORDER BY COUNT(*) DESC, SUM(b.volume) DESC;

-- name: Rep_RequestsByHospital
-- Purpose: how much blood each hospital is asking for.
SELECT h.hospital_name, COUNT(*) AS requests, SUM(r.volume) AS requested_volume_ml
FROM REQUEST r JOIN HOSPITAL h ON h.hospital_id = r.hospital_id
WHERE @bank IS NULL OR r.bank_id = @bank
GROUP BY h.hospital_name ORDER BY SUM(r.volume) DESC;

-- name: Rep_DemandVsSupply
-- Purpose: per blood type - requested volume vs usable volume (shows shortages).
SELECT t.blood_type,
       ISNULL((SELECT SUM(r.volume) FROM REQUEST r WHERE r.blood_type = t.blood_type AND (@bank IS NULL OR r.bank_id = @bank)), 0) AS requested_ml,
       ISNULL((SELECT SUM(b.volume) FROM BLOODBAGS b WHERE b.blood_type = t.blood_type AND b.availability = 'Available'
                AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE) AND (@bank IS NULL OR b.bank_id = @bank)), 0) AS available_ml
FROM (VALUES ('A+'),('A-'),('B+'),('B-'),('AB+'),('AB-'),('O+'),('O-')) t(blood_type)
ORDER BY t.blood_type;

-- ---------- Detailed reports ----------

-- name: Rep_ExpiringBags
-- Purpose: available bags that expire within @days days.
SELECT bag_id, bank_id, blood_type, volume, expiry_date, DATEDIFF(DAY, CAST(GETDATE() AS DATE), expiry_date) AS days_left
FROM BLOODBAGS
WHERE availability = 'Available' AND expiry_date BETWEEN CAST(GETDATE() AS DATE) AND DATEADD(DAY, @days, CAST(GETDATE() AS DATE))
  AND (@bank IS NULL OR bank_id = @bank)
ORDER BY expiry_date;

-- name: Rep_LowStockSupplies
SELECT m.supplies_id, m.supplies_name, m.category, m.quantity, m.bank_id, s.supplier_name
FROM MEDICALSUPPLIES m JOIN SUPPLIERS s ON s.supplier_id = m.supplier_id
WHERE m.quantity < @threshold AND (@bank IS NULL OR m.bank_id = @bank)
ORDER BY m.quantity;

-- name: Rep_ExpiringSupplies
SELECT m.supplies_id, m.supplies_name, m.category, m.quantity, m.expiry_date, m.bank_id,
       DATEDIFF(DAY, CAST(GETDATE() AS DATE), m.expiry_date) AS days_left
FROM MEDICALSUPPLIES m
WHERE m.expiry_date <= DATEADD(DAY, @days, CAST(GETDATE() AS DATE)) AND (@bank IS NULL OR m.bank_id = @bank)
ORDER BY m.expiry_date;

-- name: Rep_MachinesByStatus
SELECT bank_id, status, COUNT(*) AS machines, SUM(purchase_cost) AS purchase_cost
FROM MACHINE WHERE @bank IS NULL OR bank_id = @bank
GROUP BY bank_id, status ORDER BY bank_id, status;

-- name: Rep_CampaignsByBank
SELECT BloodBank_ID AS bank_id, COUNT(*) AS campaigns,
       SUM(CASE WHEN state = 'Active' THEN 1 ELSE 0 END) AS active,
       SUM(CASE WHEN state = 'Completed' THEN 1 ELSE 0 END) AS completed,
       SUM(budget) AS total_budget, AVG(budget) AS average_budget
FROM CAMPAIGN WHERE @bank IS NULL OR BloodBank_ID = @bank
GROUP BY BloodBank_ID ORDER BY BloodBank_ID;

-- name: Rep_StaffCostByBank
-- Purpose: head-count and monthly salary bill per bank and staff group.
SELECT bank_id, staff_group, COUNT(*) AS people, SUM(Salary) AS monthly_salaries, AVG(Salary) AS average_salary
FROM (SELECT BloodBank_ID AS bank_id, 'Managers' AS staff_group, Salary FROM BANKMANAGERS
      UNION ALL
      SELECT m.BloodBank_ID, 'Employees', e.Salary FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID
      UNION ALL
      SELECT m.BloodBank_ID, 'Doctors', d.Salary FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID) s
WHERE @bank IS NULL OR bank_id = @bank
GROUP BY bank_id, staff_group ORDER BY bank_id, staff_group;

-- name: Rep_UnmetRequests
-- Purpose: requests the chosen bank cannot cover with its current usable stock.
SELECT r.request_id, h.hospital_name, r.bank_id, r.blood_type, r.volume AS requested_ml, s.available_ml,
       r.volume - s.available_ml AS shortfall_ml
FROM REQUEST r JOIN HOSPITAL h ON h.hospital_id = r.hospital_id
CROSS APPLY (SELECT ISNULL(SUM(b.volume), 0) AS available_ml FROM BLOODBAGS b
             WHERE b.bank_id = r.bank_id AND b.blood_type = r.blood_type AND b.availability = 'Available'
               AND b.testing = 'Passed' AND b.expiry_date >= CAST(GETDATE() AS DATE)) s
WHERE s.available_ml < r.volume AND (@bank IS NULL OR r.bank_id = @bank)
ORDER BY r.volume - s.available_ml DESC;

-- ---------- Managerial (whole-network) reports ----------

-- name: Rep_NetworkOverview
-- Purpose: one row per blood bank with the main indicators side by side.
SELECT b.BloodBank_ID AS bank_id, b.BloodBank_Email AS email,
 (SELECT COUNT(*) FROM BANKMANAGERS m WHERE m.BloodBank_ID = b.BloodBank_ID) AS managers,
 (SELECT COUNT(*) FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID WHERE m.BloodBank_ID = b.BloodBank_ID) AS employees,
 (SELECT COUNT(*) FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID WHERE m.BloodBank_ID = b.BloodBank_ID) AS doctors,
 (SELECT COUNT(*) FROM PATIENT p WHERE p.BloodBank_ID = b.BloodBank_ID) AS patients,
 (SELECT COUNT(*) FROM BLOODBAGS g WHERE g.bank_id = b.BloodBank_ID AND g.availability = 'Available'
    AND g.testing = 'Passed' AND g.expiry_date >= CAST(GETDATE() AS DATE)) AS usable_bags,
 (SELECT ISNULL(SUM(g.volume), 0) FROM BLOODBAGS g WHERE g.bank_id = b.BloodBank_ID AND g.availability = 'Available'
    AND g.testing = 'Passed' AND g.expiry_date >= CAST(GETDATE() AS DATE)) AS usable_volume_ml,
 (SELECT COUNT(*) FROM REQUEST r WHERE r.bank_id = b.BloodBank_ID) AS open_requests,
 (SELECT COUNT(*) FROM CAMPAIGN c WHERE c.BloodBank_ID = b.BloodBank_ID AND c.state = 'Active') AS active_campaigns,
 (SELECT COUNT(*) FROM MACHINE k WHERE k.bank_id = b.BloodBank_ID AND k.status <> 'Working') AS machines_not_working
FROM BLOODBANK b ORDER BY b.BloodBank_ID;

-- name: Rep_FinancialSummary
-- Purpose: monthly outlays per bank for a chosen month and year (nothing needs to be stored first).
SELECT b.BloodBank_ID AS bank_id, @year AS report_year, @month AS report_month, x.monthly_salaries, x.blood_bag_value,
       x.campaign_budgets, x.machine_purchases, x.monthly_salaries + x.campaign_budgets + x.machine_purchases AS total_outlays
FROM BLOODBANK b
CROSS APPLY (SELECT
   (SELECT ISNULL(SUM(Salary), 0) FROM BANKMANAGERS WHERE BloodBank_ID = b.BloodBank_ID)
 + (SELECT ISNULL(SUM(e.Salary), 0) FROM EMPLOYEES e JOIN BANKMANAGERS m ON m.Manager_ID = e.Manager_ID WHERE m.BloodBank_ID = b.BloodBank_ID)
 + (SELECT ISNULL(SUM(d.Salary), 0) FROM DOCTORS d JOIN BANKMANAGERS m ON m.Manager_ID = d.Manager_ID WHERE m.BloodBank_ID = b.BloodBank_ID) AS monthly_salaries,
   (SELECT ISNULL(SUM(cost), 0) FROM BLOODBAGS WHERE bank_id = b.BloodBank_ID AND YEAR(receive_date) = @year AND MONTH(receive_date) = @month) AS blood_bag_value,
   (SELECT ISNULL(SUM(budget), 0) FROM CAMPAIGN WHERE BloodBank_ID = b.BloodBank_ID AND YEAR(start_date) = @year AND MONTH(start_date) = @month) AS campaign_budgets,
   (SELECT ISNULL(SUM(purchase_cost), 0) FROM MACHINE WHERE bank_id = b.BloodBank_ID AND YEAR(purchase_date) = @year AND MONTH(purchase_date) = @month) AS machine_purchases) x
WHERE @bank IS NULL OR b.BloodBank_ID = @bank
ORDER BY b.BloodBank_ID;
