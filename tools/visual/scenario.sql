-- Extra SQL of New-VisualProfile.ps1 -Scenario Full: one block per database, started by a "-- @db <file name without .db>" line.
-- cmp_source and cmp_target start from seed.sql; every other block is run on an empty database.
-- Differences cmp_source -> cmp_target: 1 table only in the source (archive_2023), 1 table only in the target (avoirs),
-- 1 extra column (produits.poids_kg), 1 index only in the target (ix_factures_numero), 1 view that differs (v_ca_par_client).

-- @db cmp_source
CREATE TABLE archive_2023 (
    id INTEGER PRIMARY KEY,
    libelle TEXT NOT NULL,
    cloture_le TEXT
);
INSERT INTO archive_2023 (libelle, cloture_le) VALUES ('Exercice 2023', '2023-12-31');
INSERT INTO clients (id, raison_sociale, ville, email, cree_le) VALUES (90000, 'Ancienne Société', 'Nantes', 'contact@ancienne.example', '2023-01-15');

-- @db cmp_target
CREATE TABLE avoirs (
    id INTEGER PRIMARY KEY,
    commande_id INTEGER NOT NULL REFERENCES commandes(id),
    montant NUMERIC NOT NULL,
    emis_le TEXT
);
ALTER TABLE produits ADD COLUMN poids_kg NUMERIC;
CREATE INDEX ix_factures_numero ON factures(numero);
DROP VIEW v_ca_par_client;
CREATE VIEW v_ca_par_client AS
SELECT c.id, c.raison_sociale, count(o.id) AS nb_commandes
FROM clients c JOIN commandes o ON o.client_id = c.id
GROUP BY c.id, c.raison_sociale;
-- Data differences on clients for the data compare (P21-46): id 10017 changed (ville), id 90000 only in the source (block above), id 90001 only in the target.
UPDATE clients SET ville = 'Brest' WHERE id = 10017;
INSERT INTO clients (id, raison_sociale, ville, email, cree_le) VALUES (90001, 'Nouvelle Société', 'Lille', NULL, '2024-05-01');

-- @db import_target
CREATE TABLE people (
    id INTEGER PRIMARY KEY,
    nom TEXT NOT NULL,
    naissance DATE,
    montant NUMERIC
);

-- @db binary_samples
CREATE TABLE media (
    id INTEGER PRIMARY KEY,
    label TEXT NOT NULL,
    content BLOB
);

-- @db geo_samples
CREATE TABLE geo (
    id INTEGER PRIMARY KEY,
    label TEXT NOT NULL,
    shape TEXT
);
