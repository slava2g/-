
BEGIN;

SELECT pg_advisory_xact_lock(86241309);

CREATE TABLE IF NOT EXISTS species (
    id          integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name        varchar(50) NOT NULL UNIQUE,
    gives_milk  boolean NOT NULL DEFAULT false,
    gives_wool  boolean NOT NULL DEFAULT false,
    is_poultry  boolean NOT NULL DEFAULT false
);

ALTER TABLE species ADD COLUMN IF NOT EXISTS gives_milk boolean NOT NULL DEFAULT false;
ALTER TABLE species ADD COLUMN IF NOT EXISTS gives_wool boolean NOT NULL DEFAULT false;
ALTER TABLE species ADD COLUMN IF NOT EXISTS is_poultry boolean NOT NULL DEFAULT false;

INSERT INTO species (name, gives_milk, gives_wool, is_poultry)
VALUES ('Корова', true,  false, false),
       ('Вівця',  false, true,  false),
       ('Коза',   true,  false, false),
       ('Свиня',  false, false, false),
       ('Курка',  false, false, true),
       ('Качка',  false, false, true),
       ('Гуска',  false, false, true)
ON CONFLICT (name) DO UPDATE
SET gives_milk = EXCLUDED.gives_milk,
    gives_wool = EXCLUDED.gives_wool,
    is_poultry = EXCLUDED.is_poultry;

CREATE TABLE IF NOT EXISTS breeds (
    id          integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name        varchar(100) NOT NULL UNIQUE,
    species_id  integer NOT NULL REFERENCES species(id)
);

INSERT INTO breeds (name, species_id)
SELECT b.name, s.id
FROM (VALUES
        ('Голштинська',            'Корова'),
        ('Джерсейська',            'Корова'),
        ('Симентальська',          'Корова'),
        ('Романівська',            'Вівця'),
        ('Асканійська тонкорунна', 'Вівця'),
        ('Зааненська',             'Коза'),
        ('Альпійська',             'Коза'),
        ('Велика біла',            'Свиня'),
        ('Ландрас',                'Свиня'),
        ('Леггорн',                'Курка'),
        ('Ломан Браун',            'Курка'),
        ('Род-айленд',            'Курка'),
        ('Московська',             'Качка'),
        ('Легарт',                 'Гуска')
     ) AS b(name, species)
JOIN species AS s ON s.name = b.species
ON CONFLICT (name) DO NOTHING;

CREATE TABLE IF NOT EXISTS feeds (
    id    integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name  varchar(100) NOT NULL UNIQUE CHECK (btrim(name) <> '')
);

CREATE TABLE IF NOT EXISTS animals (
    id          integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    ear_tag     varchar(30)  NOT NULL UNIQUE CHECK (btrim(ear_tag) <> ''),
    name        varchar(100) NOT NULL CHECK (btrim(name) <> ''),
    birth_date  date         NOT NULL,
    breed_id    integer      NOT NULL REFERENCES breeds(id)
);

CREATE TABLE IF NOT EXISTS flocks (
    id           integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name         varchar(100) NOT NULL UNIQUE CHECK (btrim(name) <> ''),
    breed_id     integer NOT NULL REFERENCES breeds(id),
    birds_count  integer NOT NULL CHECK (birds_count > 0 AND birds_count <= 1000000),
    placed_on    date    NOT NULL
);

CREATE TABLE IF NOT EXISTS milk_yields (
    id         integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    animal_id  integer NOT NULL REFERENCES animals(id) ON DELETE RESTRICT,
    milk_date  date    NOT NULL,
    liters     numeric(6, 2) NOT NULL CHECK (liters > 0 AND liters <= 9999.99),
    UNIQUE (animal_id, milk_date)
);

CREATE TABLE IF NOT EXISTS wool_harvests (
    id         integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    animal_id  integer NOT NULL REFERENCES animals(id) ON DELETE RESTRICT,
    shorn_on   date    NOT NULL,
    weight_kg  numeric(5, 2) NOT NULL CHECK (weight_kg > 0 AND weight_kg <= 999.99),
    CONSTRAINT wool_harvests_animal_date_key UNIQUE (animal_id, shorn_on)
);

CREATE TABLE IF NOT EXISTS egg_collections (
    id            integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    flock_id      integer NOT NULL REFERENCES flocks(id) ON DELETE RESTRICT,
    collected_on  date    NOT NULL,
    eggs_total    integer NOT NULL CHECK (eggs_total >= 0 AND eggs_total <= 1000000),
    eggs_broken   integer NOT NULL DEFAULT 0 CHECK (eggs_broken >= 0),
    CONSTRAINT egg_collections_flock_date_key UNIQUE (flock_id, collected_on),
    CONSTRAINT egg_collections_broken_chk CHECK (eggs_broken <= eggs_total)
);

CREATE TABLE IF NOT EXISTS feed_purchases (
    id            integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    feed_id       integer NOT NULL REFERENCES feeds(id) ON DELETE RESTRICT,
    purchased_on  date    NOT NULL,
    kilograms     numeric(8, 2) NOT NULL CHECK (kilograms > 0 AND kilograms <= 999999.99),
    cost          numeric(10, 2) NOT NULL DEFAULT 0 CHECK (cost >= 0)
);

CREATE TABLE IF NOT EXISTS feed_usage (
    id         integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    feed_id    integer NOT NULL REFERENCES feeds(id) ON DELETE RESTRICT,
    used_on    date    NOT NULL,
    kilograms  numeric(8, 2) NOT NULL CHECK (kilograms > 0 AND kilograms <= 999999.99),
    UNIQUE (feed_id, used_on)
);

CREATE TABLE IF NOT EXISTS vet_records (
    id           integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    animal_id    integer REFERENCES animals(id) ON DELETE RESTRICT,
    flock_id     integer REFERENCES flocks(id)  ON DELETE RESTRICT,
    record_date  date NOT NULL,
    kind         varchar(30)  NOT NULL
                 CHECK (kind IN ('Вакцинація', 'Огляд', 'Лікування', 'Дегельмінтизація')),
    description  varchar(300) NOT NULL CHECK (btrim(description) <> ''),
    next_due     date,
    CONSTRAINT vet_records_target_chk CHECK ((animal_id IS NULL) <> (flock_id IS NULL)),
    CONSTRAINT vet_records_next_due_chk CHECK (next_due IS NULL OR next_due >= record_date)
);

CREATE INDEX IF NOT EXISTS idx_breeds_species      ON breeds (species_id);
CREATE INDEX IF NOT EXISTS idx_animals_breed       ON animals (breed_id);
CREATE INDEX IF NOT EXISTS idx_flocks_breed        ON flocks (breed_id);
CREATE INDEX IF NOT EXISTS idx_milk_yields_date    ON milk_yields (milk_date);
CREATE INDEX IF NOT EXISTS idx_wool_harvests_date  ON wool_harvests (shorn_on);
CREATE INDEX IF NOT EXISTS idx_egg_collections_date ON egg_collections (collected_on);
CREATE INDEX IF NOT EXISTS idx_feed_usage_date     ON feed_usage (used_on);
CREATE INDEX IF NOT EXISTS idx_feed_purchases_feed ON feed_purchases (feed_id, purchased_on);
CREATE INDEX IF NOT EXISTS idx_vet_records_animal  ON vet_records (animal_id);
CREATE INDEX IF NOT EXISTS idx_vet_records_flock   ON vet_records (flock_id);
CREATE INDEX IF NOT EXISTS idx_vet_records_due     ON vet_records (next_due);

CREATE OR REPLACE FUNCTION fn_animals_not_poultry() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.breed_id IS NOT DISTINCT FROM OLD.breed_id THEN
        RETURN NEW;
    END IF;

    IF EXISTS (SELECT 1
               FROM breeds AS b
               JOIN species AS s ON s.id = b.species_id
               WHERE b.id = NEW.breed_id AND s.is_poultry) THEN
        RAISE EXCEPTION 'Птицю облікують стадами, а не окремими тваринами.'
            USING ERRCODE = 'FM002';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_animals_not_poultry ON animals;
CREATE TRIGGER trg_animals_not_poultry
    BEFORE INSERT OR UPDATE OF breed_id ON animals
    FOR EACH ROW EXECUTE FUNCTION fn_animals_not_poultry();

CREATE OR REPLACE FUNCTION fn_flocks_poultry() RETURNS trigger AS $$
BEGIN
    IF NOT EXISTS (SELECT 1
                   FROM breeds AS b
                   JOIN species AS s ON s.id = b.species_id
                   WHERE b.id = NEW.breed_id AND s.is_poultry) THEN
        RAISE EXCEPTION 'Стадо можна створити лише для породи птиці.'
            USING ERRCODE = 'FM003';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_flocks_poultry ON flocks;
CREATE TRIGGER trg_flocks_poultry
    BEFORE INSERT OR UPDATE OF breed_id ON flocks
    FOR EACH ROW EXECUTE FUNCTION fn_flocks_poultry();

CREATE OR REPLACE FUNCTION fn_milk_species() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.animal_id IS NOT DISTINCT FROM OLD.animal_id THEN
        RETURN NEW;
    END IF;

    IF NOT EXISTS (SELECT 1
                   FROM animals AS a
                   JOIN breeds  AS b ON b.id = a.breed_id
                   JOIN species AS s ON s.id = b.species_id
                   WHERE a.id = NEW.animal_id AND s.gives_milk) THEN
        RAISE EXCEPTION 'Надої можна записувати лише для молочних тварин (корова, коза).'
            USING ERRCODE = 'FM004';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_milk_species ON milk_yields;
CREATE TRIGGER trg_milk_species
    BEFORE INSERT OR UPDATE OF animal_id ON milk_yields
    FOR EACH ROW EXECUTE FUNCTION fn_milk_species();

CREATE OR REPLACE FUNCTION fn_wool_species() RETURNS trigger AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND NEW.animal_id IS NOT DISTINCT FROM OLD.animal_id THEN
        RETURN NEW;
    END IF;

    IF NOT EXISTS (SELECT 1
                   FROM animals AS a
                   JOIN breeds  AS b ON b.id = a.breed_id
                   JOIN species AS s ON s.id = b.species_id
                   WHERE a.id = NEW.animal_id AND s.gives_wool) THEN
        RAISE EXCEPTION 'Стрижку можна записувати лише для овець.'
            USING ERRCODE = 'FM005';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_wool_species ON wool_harvests;
CREATE TRIGGER trg_wool_species
    BEFORE INSERT OR UPDATE OF animal_id ON wool_harvests
    FOR EACH ROW EXECUTE FUNCTION fn_wool_species();

CREATE OR REPLACE FUNCTION fn_eggs_limit() RETURNS trigger AS $$
DECLARE
    v_birds integer;
BEGIN
    SELECT birds_count INTO v_birds FROM flocks WHERE id = NEW.flock_id;
    IF NEW.eggs_total > v_birds THEN
        RAISE EXCEPTION 'Зібрано % яєць, а в стаді лише % птахів (не більше одного яйця від птаха за добу).',
            NEW.eggs_total, v_birds
            USING ERRCODE = 'FM006';
    END IF;
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_eggs_limit ON egg_collections;
CREATE TRIGGER trg_eggs_limit
    BEFORE INSERT OR UPDATE OF flock_id, eggs_total ON egg_collections
    FOR EACH ROW EXECUTE FUNCTION fn_eggs_limit();

CREATE OR REPLACE FUNCTION fn_feed_balance(p_feed_id integer) RETURNS numeric AS $$
    SELECT COALESCE((SELECT SUM(kilograms) FROM feed_purchases WHERE feed_id = p_feed_id), 0)
         - COALESCE((SELECT SUM(kilograms) FROM feed_usage     WHERE feed_id = p_feed_id), 0);
$$ LANGUAGE sql;

CREATE OR REPLACE FUNCTION fn_feed_usage_balance() RETURNS trigger AS $$
BEGIN
    IF fn_feed_balance(NEW.feed_id) < 0 THEN
        RAISE EXCEPTION 'Недостатньо корму на складі: після цієї витрати залишок став би від''ємним.'
            USING ERRCODE = 'FM001';
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_feed_usage_balance ON feed_usage;
CREATE TRIGGER trg_feed_usage_balance
    AFTER INSERT OR UPDATE OF feed_id, kilograms ON feed_usage
    FOR EACH ROW EXECUTE FUNCTION fn_feed_usage_balance();

CREATE OR REPLACE FUNCTION fn_feed_purchase_balance() RETURNS trigger AS $$
BEGIN
    IF fn_feed_balance(OLD.feed_id) < 0 THEN
        RAISE EXCEPTION 'Закупівлю не можна змінити або видалити: частину цього корму вже витрачено.'
            USING ERRCODE = 'FM001';
    END IF;
    RETURN NULL;
END;
$$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_feed_purchase_balance ON feed_purchases;
CREATE TRIGGER trg_feed_purchase_balance
    AFTER UPDATE OF feed_id, kilograms OR DELETE ON feed_purchases
    FOR EACH ROW EXECUTE FUNCTION fn_feed_purchase_balance();

CREATE OR REPLACE VIEW v_feed_balance AS
SELECT f.id,
       f.name,
       COALESCE(p.total, 0) AS purchased_kg,
       COALESCE(u.total, 0) AS used_kg,
       COALESCE(p.total, 0) - COALESCE(u.total, 0) AS balance_kg
FROM feeds AS f
LEFT JOIN (SELECT feed_id, SUM(kilograms) AS total FROM feed_purchases GROUP BY feed_id) AS p ON p.feed_id = f.id
LEFT JOIN (SELECT feed_id, SUM(kilograms) AS total FROM feed_usage     GROUP BY feed_id) AS u ON u.feed_id = f.id;

CREATE TABLE IF NOT EXISTS farm_users (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    username varchar(80) NOT NULL UNIQUE CHECK (username <> ''),
    password_hash text NOT NULL
);

CREATE TABLE IF NOT EXISTS notifications (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id integer NOT NULL REFERENCES farm_users(id) ON DELETE CASCADE,
    message text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    read_at timestamptz
);

CREATE INDEX IF NOT EXISTS notifications_user_id_index ON notifications (user_id, id DESC);

COMMIT;
