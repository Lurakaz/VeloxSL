#!/bin/sh
# slow.sh <rate>: what the server sends goes over a link of this rate (200mbit), and the other direction stays as it is.
set -e
tc qdisc add dev lo root handle 1: htb default 20
tc class add dev lo parent 1: classid 1:10 htb rate "$1" burst 32kb quantum 3000
tc class add dev lo parent 1: classid 1:20 htb rate 10gbit quantum 60000
tc qdisc add dev lo parent 1:10 pfifo limit 1000
tc filter add dev lo protocol ip parent 1: prio 1 u32 match ip sport 7777 0xffff flowid 1:10
