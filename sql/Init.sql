-- Atendimento schema: run once in an empty service database.
CREATE TABLE customers
(
    id       UUID PRIMARY KEY,
    name     VARCHAR(100) NOT NULL,
    document VARCHAR(100) NOT NULL UNIQUE,
    phone    VARCHAR(100) NOT NULL,
    email    VARCHAR(100) NOT NULL,
    status   VARCHAR(8) NOT NULL DEFAULT 'Active',
    CONSTRAINT customers_status_check CHECK (status IN ('Active', 'Inactive'))
);

INSERT INTO customers(id, name, document, phone, email)
VALUES ('445b6ba5-523b-426f-9aaa-164754c203ca', 'Fulano', '662.119.730-63', '(11) 91234-5678', 'fulano@gmail.com');

-- Retain the revision after deletion so a pending access revocation can be retried.
CREATE TABLE customer_access_sync
(
    customer_id UUID PRIMARY KEY,
    revision    BIGINT NOT NULL CHECK (revision > 0),
    operation   VARCHAR(6) NOT NULL CHECK (operation IN ('create', 'update', 'revoke')),
    pending     BOOLEAN NOT NULL
);

CREATE TABLE vehicles
(
    id                UUID PRIMARY KEY,
    customer_document VARCHAR(100) NOT NULL REFERENCES customers (document),
    brand             VARCHAR(100) NOT NULL,
    model             VARCHAR(100) NOT NULL,
    year              INT          NOT NULL,
    license_plate     VARCHAR(7)   NOT NULL UNIQUE
);

INSERT INTO vehicles(id, customer_document, brand, model, year, license_plate)
VALUES ('60ec3776-ac80-47b4-a3a3-dd21e3e15361', '662.119.730-63', 'Honda', 'Civic', 2025, 'CVC2025');
