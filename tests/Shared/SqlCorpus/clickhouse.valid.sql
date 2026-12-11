select 1
-- ---
select 1 # a hash comment
-- ---
select 1 -- a dash comment
-- ---
select /* a /* nested */ comment */ 2
-- ---
select 'it\'s', 'it''s', "a b", `c``d` from (select 1 as "a b", 2 as `c``d`)
-- ---
select name, `engine` from system.tables where database = 'system' order by name limit 3
-- ---
select number, number % 3 as m from system.numbers limit 10
-- ---
select count(), uniq(number), uniqExact(number), groupArray(number) from numbers(10)
-- ---
select quantile(0.5)(number) from numbers(10)
-- unsupported: parametric aggregate calls f(p)(x) are not parsed yet (P22-24)
-- ---
select toDate('2026-11-27'), toDateTime('2026-11-27 10:00:00'), toStartOfDay(now()), today() >= toDate('2026-01-01')
-- ---
select if(number > 1, 'big', 'small'), multiIf(number = 0, 'zero', number = 1, 'one', 'many') from numbers(3)
-- ---
select arrayJoin([1, 2, 3]) as x
-- unsupported: array literals are not parsed yet (P22-24)
-- ---
select length('abc'), lower('ABC'), upper('abc'), concat('a', 'b'), substring('abcdef', 2, 3), replaceAll('aXa', 'X', '-')
-- ---
select JSONExtractString('{"a": "b"}', 'a'), JSONExtractInt('{"a": 4}', 'a'), JSONExtract('{"a": [1, 2]}', 'a', 'Array(UInt8)')
-- ---
select cast(1 as UInt8), 1::UInt16, toInt64('5'), toString(5)
-- ---
select n from (select number as n from numbers(5)) where n between 1 and 3 and n not in (2)
-- ---
select c.name, count() from system.columns c group by c.name having count() > 0 order by 2 desc limit 2
-- ---
select number from numbers(5) order by number desc limit 2 offset 1
-- ---
with 3 as k select number * k from numbers(3)
-- unsupported: WITH <expression> AS <name> is not parsed yet (P22-24)
-- ---
select * from (select 1 as a) as l inner join (select 1 as a) as r on l.a = r.a
-- ---
select * from (select 1 as a) as l left join (select 1 as a) as r using (a)
-- ---
select 1 union all select 2
-- ---
select case when number = 1 then 'y' else 'n' end from numbers(2)
-- ---
select 'a' || 'b'
-- ---
select [1, 2][1], (1, 'a').2
-- unsupported: array literals, subscripts and tuple access are not parsed yet (P22-24)
-- ---
-- statements: 2
select 1;
select 2
-- ---
show tables
-- ---
describe table system.one
-- ---
exists table system.one
-- ---
explain select 1
-- ---
select 1 settings max_threads = 1
-- unsupported: SETTINGS is not parsed yet (P22-24)
-- ---
select id from customers final
-- unsupported: FINAL is not parsed yet (P22-24)
-- ---
select id from customers prewhere id > 0
-- unsupported: PREWHERE is not parsed yet (P22-24)
-- ---
select x from (select [1, 2] as a) array join a as x
-- unsupported: ARRAY JOIN is not parsed yet (P22-24)
-- ---
select number from numbers(5) limit 1 by number
-- unsupported: LIMIT n BY is not parsed yet (P22-24)
