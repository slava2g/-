BEGIN;

INSERT INTO animals (ear_tag, name, birth_date, breed_id)
SELECT v.tag, v.name, CURRENT_DATE - v.age_days, b.id
FROM (VALUES
    ('UA-1001', 'Зірка',     1900, 'Голштинська'),
    ('UA-1002', 'Мілка',     1750, 'Голштинська'),
    ('UA-1003', 'Ромашка',   1500, 'Джерсейська'),
    ('UA-1004', 'Лиска',     1300, 'Симентальська'),
    ('UA-1005', 'Бурка',     1100, 'Симентальська'),
    ('UA-2001', 'Сніжка',    1000, 'Романівська'),
    ('UA-2002', 'Кучерявка',  900, 'Романівська'),
    ('UA-2003', 'Білка',      800, 'Асканійська тонкорунна'),
    ('UA-2004', 'Хмаринка',   700, 'Асканійська тонкорунна'),
    ('UA-3001', 'Мавка',      850, 'Зааненська'),
    ('UA-3002', 'Рада',       650, 'Альпійська'),
    ('UA-4001', 'Хавронія',   400, 'Велика біла'),
    ('UA-4002', 'Пахом',      380, 'Ландрас')
) AS v(tag, name, age_days, breed)
JOIN breeds AS b ON b.name = v.breed
ON CONFLICT (ear_tag) DO NOTHING;

INSERT INTO flocks (name, breed_id, birds_count, placed_on)
SELECT v.name, b.id, v.cnt, CURRENT_DATE - v.age_days
FROM (VALUES
    ('Курник №1', 'Леггорн',     120, 400),
    ('Курник №2', 'Ломан Браун',  80, 300),
    ('Качатник',  'Московська',   40, 250)
) AS v(name, breed, cnt, age_days)
JOIN breeds AS b ON b.name = v.breed
ON CONFLICT (name) DO NOTHING;

INSERT INTO feeds (name)
VALUES ('Сіно'), ('Силос кукурудзяний'), ('Комбікорм для ВРХ'), ('Зерно пшениці'), ('Комбікорм для птиці')
ON CONFLICT (name) DO NOTHING;

INSERT INTO feed_purchases (feed_id, purchased_on, kilograms, cost)
SELECT f.id, CURRENT_DATE - v.days_ago, v.kg, v.cost
FROM (VALUES
    ('Сіно',                 60, 4000.00,  16000.00),
    ('Силос кукурудзяний',   60, 6000.00,  12000.00),
    ('Комбікорм для ВРХ',    45, 2500.00,  25000.00),
    ('Зерно пшениці',        45, 1500.00,  12000.00),
    ('Комбікорм для птиці',  40, 1200.00,  13200.00)
) AS v(feed, days_ago, kg, cost)
JOIN feeds AS f ON f.name = v.feed
WHERE NOT EXISTS (SELECT 1 FROM feed_purchases);

INSERT INTO feed_usage (feed_id, used_on, kilograms)
SELECT f.id, CURRENT_DATE - d, v.base + (d % 4) * v.step
FROM generate_series(0, 24) AS d
CROSS JOIN (VALUES
    ('Сіно',                 60.00, 2.50),
    ('Силос кукурудзяний',   90.00, 3.00),
    ('Комбікорм для ВРХ',    30.00, 1.50),
    ('Зерно пшениці',        15.00, 1.00),
    ('Комбікорм для птиці',  14.00, 0.50)
) AS v(feed, base, step)
JOIN feeds AS f ON f.name = v.feed
ON CONFLICT (feed_id, used_on) DO NOTHING;

INSERT INTO milk_yields (animal_id, milk_date, liters)
SELECT a.id,
       CURRENT_DATE - d,
       CASE a.ear_tag
            WHEN 'UA-1001' THEN 24.0 WHEN 'UA-1002' THEN 22.5 WHEN 'UA-1003' THEN 17.0
            WHEN 'UA-1004' THEN 19.5 WHEN 'UA-1005' THEN 18.0
            WHEN 'UA-3001' THEN 3.5  ELSE 3.0
       END + ((d * 7 + a.id) % 9) * 0.3
FROM animals AS a
CROSS JOIN generate_series(0, 24) AS d
WHERE a.ear_tag IN ('UA-1001','UA-1002','UA-1003','UA-1004','UA-1005','UA-3001','UA-3002')
ON CONFLICT (animal_id, milk_date) DO NOTHING;

INSERT INTO wool_harvests (animal_id, shorn_on, weight_kg)
SELECT a.id, CURRENT_DATE - v.days_ago, v.kg
FROM (VALUES
    ('UA-2001', 170, 3.20), ('UA-2002', 170, 3.60),
    ('UA-2003', 168, 4.10), ('UA-2004', 168, 3.90),
    ('UA-2001', 10,  0.80), ('UA-2003', 9,   1.10)
) AS v(tag, days_ago, kg)
JOIN animals AS a ON a.ear_tag = v.tag
ON CONFLICT ON CONSTRAINT wool_harvests_animal_date_key DO NOTHING;

INSERT INTO egg_collections (flock_id, collected_on, eggs_total, eggs_broken)
SELECT fl.id,
       CURRENT_DATE - d,
       LEAST(fl.birds_count, FLOOR(fl.birds_count * (0.62 + ((d * 3 + fl.id) % 6) * 0.04))::int),
       (d + fl.id) % 4
FROM flocks AS fl
CROSS JOIN generate_series(0, 24) AS d
ON CONFLICT ON CONSTRAINT egg_collections_flock_date_key DO NOTHING;

INSERT INTO vet_records (animal_id, record_date, kind, description, next_due)
SELECT a.id, CURRENT_DATE - v.days_ago, v.kind, v.descr, CURRENT_DATE + v.due_in
FROM (VALUES
    ('UA-1001', 40, 'Вакцинація',       'Щеплення проти ящуру',                  140),
    ('UA-1002', 35, 'Огляд',            'Плановий огляд, стан задовільний',      NULL),
    ('UA-1003', 20, 'Лікування',        'Лікування маститу, курс антибіотиків',  7),
    ('UA-2001', 60, 'Дегельмінтизація', 'Обробка від гельмінтів',               120),
    ('UA-2003', 15, 'Вакцинація',       'Щеплення проти ентеротоксемії',        165),
    ('UA-4001', 30, 'Вакцинація',       'Щеплення проти бешихи',                150)
) AS v(tag, days_ago, kind, descr, due_in)
JOIN animals AS a ON a.ear_tag = v.tag
WHERE NOT EXISTS (SELECT 1 FROM vet_records WHERE animal_id IS NOT NULL);

INSERT INTO vet_records (flock_id, record_date, kind, description, next_due)
SELECT fl.id, CURRENT_DATE - v.days_ago, v.kind, v.descr, CURRENT_DATE + v.due_in
FROM (VALUES
    ('Курник №1', 25, 'Вакцинація', 'Щеплення проти хвороби Ньюкасла', 5),
    ('Курник №2', 12, 'Огляд',      'Плановий огляд птиці',            NULL)
) AS v(flock, days_ago, kind, descr, due_in)
JOIN flocks AS fl ON fl.name = v.flock
WHERE NOT EXISTS (SELECT 1 FROM vet_records WHERE flock_id IS NOT NULL);

COMMIT;
