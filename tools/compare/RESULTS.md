# Every measurement

rust-sl 1.6.0, built from its own source the way its releases are, and VeloxSL 1.0.0, the program in the package for Linux, on 29 December 2026.
A virtual machine with two cores of an Intel Xeon at 2.30 GHz, Linux 6.18. The servers took turns, and every number is the median of the runs,
with the smallest and the largest one in brackets. [`results.json`](results.json) has every run by itself.

Others share the machine, so the processor time of both servers varies by up to a half from one round to the next, and by more where there is little to do.

`small` and `cedmod` are VeloxSL with plugins for LabAPI: one that does next to nothing, and CedMod with a stand-in for its panel on the same machine.

### Players over the network

| Players | Server | CPU, % of a core | Frame p99, ms | Longest frame, ms | Position p50, ms old | p99 | Datagrams/s each | kB/s each | Memory, MB | Runs |
|--:|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| 1 | rust-sl | 4.7 (4.0 to 5.2) | 17.7 (17.5 to 18.1) | 18.6 (18.1 to 18.9) | 0.0 (0.0 to 0.0) | 0.0 (0.0 to 0.0) | 122 (107 to 122) | 6.4 (5.7 to 6.4) | 200 (199 to 200) | 3 |
| 1 | veloxsl | 2.0 (1.0 to 2.7) | 17.1 (16.8 to 17.1) | 18.2 (17.2 to 19.2) | 0.0 (0.0 to 0.0) | 0.0 (0.0 to 0.0) | 62 (62 to 62) | 4.8 (4.8 to 4.8) | 224 (223 to 225) | 3 |
| 20 | rust-sl | 9.3 (8.0 to 10.5) | 18.6 (18.4 to 19.0) | 19.9 (19.5 to 20.3) | 7.2 (7.1 to 8.4) | 21.3 (15.3 to 21.5) | 99 (98 to 113) | 8.0 (7.9 to 8.3) | 204 (203 to 205) | 3 |
| 20 | veloxsl | 3.9 (3.8 to 4.0) | 17.3 (17.1 to 17.4) | 17.8 (17.7 to 17.9) | 11.0 (10.4 to 11.2) | 14.1 (13.4 to 14.3) | 62 (62 to 62) | 7.0 (7.0 to 7.0) | 228 (227 to 228) | 3 |
| 50 | rust-sl | 15.2 (13.6 to 19.0) | 19.8 (18.9 to 20.9) | 22.3 (22.2 to 24.3) | 11.2 (11.2 to 13.5) | 22.2 (21.2 to 22.2) | 110 (110 to 111) | 11.9 (11.9 to 11.9) | 210 (209 to 211) | 3 |
| 50 | veloxsl | 6.5 (6.2 to 7.2) | 17.4 (17.2 to 17.5) | 18.4 (18.3 to 18.7) | 7.9 (7.8 to 8.0) | 14.6 (14.5 to 14.9) | 62 (62 to 62) | 10.7 (10.7 to 10.7) | 238 (238 to 239) | 3 |
| 100 | rust-sl | 29.2 (27.2 to 31.7) | 20.4 (20.4 to 20.4) | 22.1 (21.8 to 24.8) | 13.4 (12.3 to 14.2) | 24.4 (24.2 to 25.4) | 107 (105 to 108) | 18.1 (18.0 to 18.1) | 221 (220 to 221) | 3 |
| 100 | veloxsl | 11.5 (11.1 to 11.6) | 17.6 (17.4 to 17.6) | 18.8 (18.6 to 18.8) | 9.9 (9.6 to 10.0) | 17.8 (17.6 to 17.8) | 62 (62 to 62) | 17.0 (17.0 to 17.0) | 248 (248 to 249) | 3 |
| 200 | rust-sl | 50.4 (49.3 to 65.6) | 20.6 (20.5 to 23.4) | 22.9 (22.5 to 24.5) | 18.4 (17.3 to 18.5) | 27.8 (27.5 to 30.7) | 105 (101 to 106) | 31.0 (30.9 to 31.0) | 249 (249 to 250) | 3 |
| 200 | veloxsl | 22.9 (17.2 to 27.2) | 17.6 (17.3 to 18.8) | 18.4 (18.0 to 20.4) | 11.6 (10.4 to 11.6) | 19.6 (19.0 to 20.7) | 62 (62 to 62) | 29.9 (29.8 to 29.9) | 276 (276 to 277) | 3 |

### The same with plugins for LabAPI

| Players | Server | CPU, % of a core | Frame p99, ms | Longest frame, ms | Position p99, ms old | Memory, MB | Runs |
|--:|---|--:|--:|--:|--:|--:|--:|
| 20 | cedmod | 14.2 (12.8 to 17.4) | 18.6 (18.2 to 19.4) | 24.1 (20.8 to 24.2) | 15.4 (9.2 to 20.4) | 498 (495 to 503) | 3 |
| 20 | small | 6.2 (6.0 to 10.2) | 17.4 (17.3 to 18.4) | 17.9 (17.8 to 20.1) | 9.8 (7.3 to 16.3) | 440 (435 to 442) | 3 |
| 50 | cedmod | 29.5 (28.2 to 30.2) | 18.2 (17.9 to 18.2) | 21.6 (21.3 to 25.0) | 20.8 (20.0 to 21.3) | 521 (518 to 523) | 3 |
| 50 | small | 12.0 (9.2 to 15.2) | 17.7 (17.3 to 18.4) | 19.4 (17.7 to 20.1) | 17.1 (14.5 to 18.0) | 462 (458 to 463) | 3 |
| 100 | cedmod | 40.0 (38.2 to 44.9) | 19.3 (19.3 to 20.6) | 25.2 (25.1 to 25.7) | 22.9 (22.3 to 24.8) | 552 (547 to 564) | 3 |
| 100 | small | 15.2 (11.1 to 18.8) | 18.1 (17.3 to 18.1) | 21.0 (17.5 to 21.2) | 18.3 (17.6 to 19.3) | 491 (491 to 499) | 3 |

### New roles for ten walking players at a time, ping 50 ms

| Players | Server | CPU, % of a core | Longest frame, ms | Frames over 25 ms | Runs |
|--:|---|--:|--:|--:|--:|
| 100 | rust-sl | 25.9 (23.9 to 28.2) | 66.8 (64.8 to 73.2) | 5 (5 to 6) | 3 |
| 100 | veloxsl | 11.8 (7.0 to 13.7) | 18.4 (17.8 to 19.1) | 0 (0 to 0) | 3 |

### rust-sl's dummies, standing

| Players | Server | CPU, % of a core | Frames/s | Frame p95, ms | p99 | Memory, MB | Runs |
|--:|---|--:|--:|--:|--:|--:|--:|
| 0 | rust-sl | 3.8 (1.6 to 4.7) | 60.0 (60.0 to 60.0) | 17.8 (17.5 to 17.8) | 18.0 (17.6 to 18.1) | 192 (191 to 192) | 3 |
| 0 | veloxsl | 1.0 (0.9 to 2.8) | 60.0 (60.0 to 60.0) | 16.8 (16.8 to 16.9) | 16.9 (16.9 to 17.2) | 223 (221 to 223) | 3 |
| 10 | rust-sl | 6.9 (3.4 to 7.3) | 60.0 (60.0 to 60.0) | 17.8 (17.5 to 17.8) | 18.0 (17.6 to 18.2) | 197 (197 to 198) | 3 |
| 10 | veloxsl | 3.9 (0.9 to 5.0) | 60.0 (60.0 to 60.0) | 17.1 (16.7 to 17.2) | 17.2 (16.8 to 17.4) | 221 (221 to 222) | 3 |
| 25 | rust-sl | 6.2 (5.4 to 6.2) | 60.0 (60.0 to 60.0) | 17.8 (17.6 to 17.8) | 18.2 (17.7 to 18.2) | 198 (197 to 198) | 3 |
| 25 | veloxsl | 5.2 (3.8 to 5.4) | 60.0 (60.0 to 60.0) | 17.1 (16.9 to 17.2) | 17.2 (17.0 to 17.5) | 222 (221 to 222) | 3 |
| 50 | rust-sl | 9.6 (9.4 to 12.7) | 60.0 (60.0 to 60.0) | 17.9 (17.9 to 18.2) | 18.4 (18.4 to 18.8) | 199 (199 to 199) | 3 |
| 50 | veloxsl | 4.2 (3.9 to 5.9) | 60.0 (60.0 to 60.0) | 17.0 (16.9 to 17.2) | 17.1 (17.0 to 17.6) | 224 (222 to 225) | 3 |
| 100 | rust-sl | 13.6 (9.1 to 15.3) | 60.0 (60.0 to 60.0) | 17.9 (17.6 to 18.7) | 18.1 (17.7 to 19.3) | 200 (199 to 201) | 3 |
| 100 | veloxsl | 7.8 (5.9 to 7.9) | 60.0 (60.0 to 60.0) | 17.0 (16.9 to 17.2) | 17.3 (17.2 to 17.6) | 225 (222 to 225) | 3 |

### rust-sl's dummies, active

| Players | Server | CPU, % of a core | Frames/s | Frame p95, ms | p99 | Memory, MB | Runs |
|--:|---|--:|--:|--:|--:|--:|--:|
| 10 | rust-sl | 8.4 (6.1 to 9.3) | 60.0 (60.0 to 60.0) | 18.0 (17.9 to 18.0) | 18.5 (18.2 to 18.6) | 201 (200 to 206) | 3 |
| 10 | veloxsl | 5.3 (2.3 to 6.5) | 60.0 (60.0 to 60.0) | 17.2 (17.0 to 17.2) | 17.5 (17.2 to 17.5) | 226 (225 to 227) | 3 |
| 25 | rust-sl | 11.2 (8.7 to 11.7) | 60.0 (60.0 to 60.0) | 18.2 (17.9 to 18.4) | 19.0 (18.8 to 19.2) | 207 (202 to 207) | 3 |
| 25 | veloxsl | 5.9 (4.7 to 6.0) | 60.0 (60.0 to 60.0) | 17.4 (17.2 to 17.5) | 17.8 (17.6 to 18.0) | 227 (226 to 229) | 3 |
| 50 | rust-sl | 20.0 (17.7 to 20.2) | 60.0 (60.0 to 60.0) | 19.5 (19.0 to 19.6) | 21.0 (20.1 to 24.8) | 208 (203 to 209) | 3 |
| 50 | veloxsl | 9.5 (8.3 to 9.8) | 60.0 (60.0 to 60.0) | 17.6 (17.6 to 17.8) | 18.3 (18.1 to 18.4) | 231 (229 to 232) | 3 |
| 100 | rust-sl | 30.3 (29.3 to 30.6) | 60.0 (60.0 to 60.0) | 20.4 (20.0 to 20.8) | 22.2 (21.4 to 23.3) | 210 (206 to 210) | 3 |
| 100 | veloxsl | 15.6 (14.3 to 15.7) | 60.0 (60.0 to 60.0) | 18.6 (18.4 to 18.7) | 19.8 (19.4 to 19.8) | 235 (233 to 237) | 3 |

### Start

| | Server | Until it waits for players, s | Memory then, MB | Runs |
|---|---|--:|--:|--:|
| 0 | rust-sl | 0.18 (0.16 to 0.19) | 192 (191 to 192) | 6 |
| 0 | veloxsl | 0.18 (0.16 to 0.22) | 221 (219 to 224) | 6 |

## The server for 14.2.9

On 30 December 2026, the programs for Linux with both versions, each with the clients and the map of its own version. They took turns, with nothing else
running on the machine. rust-sl has no server for 14.2.9.

### Players over the network

| Players | Server | CPU, % of a core | Frame p99, ms | Longest frame, ms | Position p50, ms old | p99 | Datagrams/s each | kB/s each | Memory, MB | Runs |
|--:|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| 1 | veloxsl for 14.2.9 | 1.4 (1.2 to 1.6) | 16.8 (16.8 to 16.8) | 17.0 (17.0 to 17.1) | 0.0 (0.0 to 0.0) | 0.0 (0.0 to 0.0) | 62 (62 to 62) | 4.8 (4.8 to 4.8) | 190 (189 to 190) | 2 |
| 1 | veloxsl for 15.0 | 2.8 (2.5 to 3.0) | 17.1 (17.1 to 17.1) | 17.3 (17.3 to 17.4) | 0.0 (0.0 to 0.0) | 0.0 (0.0 to 0.0) | 62 (62 to 62) | 4.8 (4.8 to 4.8) | 223 (223 to 223) | 2 |
| 20 | veloxsl for 14.2.9 | 4.0 (3.9 to 4.4) | 17.3 (17.1 to 18.5) | 17.8 (17.6 to 19.7) | 10.7 (10.6 to 11.2) | 13.9 (13.6 to 14.0) | 62 (62 to 62) | 6.8 (6.8 to 6.8) | 193 (192 to 193) | 3 |
| 20 | veloxsl for 15.0 | 5.0 (4.7 to 5.2) | 17.2 (17.1 to 17.2) | 18.5 (18.5 to 18.7) | 11.0 (10.3 to 11.1) | 14.3 (13.9 to 14.5) | 62 (62 to 62) | 7.1 (7.1 to 7.1) | 228 (228 to 228) | 3 |
| 50 | veloxsl for 14.2.9 | 7.1 (6.5 to 7.9) | 17.5 (17.2 to 17.6) | 17.9 (17.9 to 19.4) | 8.1 (7.7 to 8.1) | 14.5 (14.1 to 16.5) | 62 (62 to 62) | 10.4 (10.4 to 10.4) | 200 (199 to 200) | 3 |
| 50 | veloxsl for 15.0 | 8.5 (8.2 to 9.5) | 17.6 (17.3 to 17.7) | 18.4 (18.0 to 21.8) | 7.8 (7.6 to 8.3) | 16.5 (14.5 to 17.1) | 62 (62 to 62) | 10.7 (10.7 to 10.7) | 237 (236 to 238) | 3 |
| 100 | veloxsl for 14.2.9 | 14.1 (12.2 to 14.2) | 18.4 (17.6 to 18.6) | 20.3 (18.5 to 20.3) | 10.2 (9.9 to 12.5) | 18.6 (17.6 to 18.7) | 62 (62 to 62) | 15.9 (15.8 to 16.0) | 209 (209 to 210) | 3 |
| 100 | veloxsl for 15.0 | 12.7 (12.5 to 13.6) | 17.8 (17.6 to 17.9) | 19.1 (18.2 to 19.3) | 10.9 (10.2 to 11.8) | 18.0 (17.7 to 18.2) | 62 (62 to 62) | 17.0 (16.8 to 17.0) | 248 (247 to 249) | 3 |
| 200 | veloxsl for 14.2.9 | 24.0 (23.4 to 25.2) | 18.8 (18.5 to 19.2) | 19.7 (19.7 to 22.4) | 11.6 (11.6 to 12.3) | 20.1 (19.9 to 20.3) | 62 (62 to 62) | 27.6 (27.6 to 27.6) | 236 (234 to 236) | 3 |
| 200 | veloxsl for 15.0 | 24.4 (24.2 to 27.8) | 18.7 (18.7 to 18.8) | 20.2 (20.0 to 23.7) | 11.5 (11.2 to 11.7) | 20.1 (20.0 to 20.8) | 62 (62 to 62) | 29.8 (29.7 to 29.9) | 277 (276 to 278) | 3 |
