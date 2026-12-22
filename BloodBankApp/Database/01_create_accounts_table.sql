
USE BLOOD_bANK_NETWORK;
GO

IF OBJECT_ID('USER_ACCOUNTS', 'U') IS NULL
BEGIN
    CREATE TABLE USER_ACCOUNTS(
        Account_ID     INT IDENTITY(1,1) PRIMARY KEY,
        Username       VARCHAR(50)  NOT NULL UNIQUE,
        Password_Hash  VARCHAR(200) NOT NULL,
        Role           VARCHAR(20)  NOT NULL CHECK (Role IN ('Admin','Employee','Doctor','Donor','Hospital')),
        Is_Active      BIT          NOT NULL DEFAULT 1,
        Manager_ID     INT NULL,
        Employee_ID    INT NULL,
        Doctor_ID      INT NULL,
        Hospital_ID    INT NULL,
        Donor_ID       INT NULL,
        Created_At     DATETIME2(0) NOT NULL DEFAULT SYSDATETIME(),
        FOREIGN KEY (Manager_ID)  REFERENCES BANKMANAGERS(Manager_ID),
        FOREIGN KEY (Employee_ID) REFERENCES EMPLOYEES(Employee_ID),
        FOREIGN KEY (Doctor_ID)   REFERENCES DOCTORS(Doctor_ID),
        FOREIGN KEY (Hospital_ID) REFERENCES HOSPITAL(hospital_id),
        CONSTRAINT CK_Account_Link CHECK (
            (Role='Admin'    AND Manager_ID  IS NOT NULL AND Employee_ID IS NULL AND Doctor_ID IS NULL AND Hospital_ID IS NULL AND Donor_ID IS NULL) OR
            (Role='Employee' AND Employee_ID IS NOT NULL AND Manager_ID  IS NULL AND Doctor_ID IS NULL AND Hospital_ID IS NULL AND Donor_ID IS NULL) OR
            (Role='Doctor'   AND Doctor_ID   IS NOT NULL AND Manager_ID  IS NULL AND Employee_ID IS NULL AND Hospital_ID IS NULL AND Donor_ID IS NULL) OR
            (Role='Hospital' AND Hospital_ID IS NOT NULL AND Manager_ID  IS NULL AND Employee_ID IS NULL AND Doctor_ID IS NULL AND Donor_ID IS NULL) OR
            (Role='Donor'    AND Donor_ID    IS NOT NULL AND Manager_ID  IS NULL AND Employee_ID IS NULL AND Doctor_ID IS NULL AND Hospital_ID IS NULL)
        )
    );

    CREATE UNIQUE INDEX UX_Account_Manager  ON USER_ACCOUNTS(Manager_ID)  WHERE Manager_ID  IS NOT NULL;
    CREATE UNIQUE INDEX UX_Account_Employee ON USER_ACCOUNTS(Employee_ID) WHERE Employee_ID IS NOT NULL;
    CREATE UNIQUE INDEX UX_Account_Doctor   ON USER_ACCOUNTS(Doctor_ID)   WHERE Doctor_ID   IS NOT NULL;
    CREATE UNIQUE INDEX UX_Account_Hospital ON USER_ACCOUNTS(Hospital_ID) WHERE Hospital_ID IS NOT NULL;
    CREATE UNIQUE INDEX UX_Account_Donor    ON USER_ACCOUNTS(Donor_ID)    WHERE Donor_ID    IS NOT NULL;
END
GO
