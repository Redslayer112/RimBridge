# bills
> game 1.6.4633 | fixture


## workbenches

### #1
- bench: Steel butcher table
- def: TableButcher
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|
  | butcher creature | butcher creature | no | Forever | no | no | 0 | 20 | yes |

### #2
- bench: Wooden art bench
- def: TableSculpting
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | remaining | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make small sculpture | make small sculpture | no | RepeatCount | 0 | no | no | 0 | 20 | no |
  | make small sculpture | make small sculpture | no | RepeatCount | 1 | no | no | 0 | 20 | yes |

### #3
- bench: Machining table
- def: TableMachining
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | remaining | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make chain shotgun | make chain shotgun | no | RepeatCount | 2 | no | no | 0 | 20 | yes |
  | shred mechanoid or drone | shred mechanoid or drone | no | RepeatCount | 10 | no | no | 0 | 20 | yes |
  | make heavy SMG | make heavy SMG | no | RepeatCount | 0 | no | no | 0 | 20 | no |

### #4
- bench: Electric stove
- def: ElectricStove
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | cook simple meal | cook simple meal | no | TargetCount | 15 | no | no | 0 | 20 | yes |
  | cook carnivore lavish meal x4 | cook carnivore lavish meal x4 | yes | TargetCount | 25 | no | no | 0 | 20 | no |
  | cook vegetarian lavish meal x4 | cook vegetarian lavish meal x4 | yes | TargetCount | 15 | no | no | 0 | 20 | no |
  | cook lavish meal | cook lavish meal | yes | TargetCount | 15 | no | no | 0 | 20 | no |

### #5
- bench: Brewery
- def: Brewery
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make wort | make wort | no | TargetCount | 10 | no | no | 0 | 20 | yes |

### #6
- bench: Steel electric tailor bench
- def: ElectricTailoringBench
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make parka | make parka | no | TargetCount | 1 | no | no | 0 | 20 | no |
  | make button-down shirt | make button-down shirt | yes | TargetCount | 1 | no | no | 10 | 20 | no |
  | make duster | make duster | no | TargetCount | 1 | no | no | 10 | 20 | yes |
  | make pants | make pants | yes | TargetCount | 1 | no | no | 10 | 20 | no |

### #7
- bench: Electric smelter
- def: ElectricSmelter
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now | remaining |
  |---|---|---|---|---|---|---|---|---|---|---|
  | smelt metal from slag | smelt metal from slag | no | TargetCount | 20 | no | no | 0 | 20 | yes |  |
  | smelt or destroy thing | smelt or destroy thing | no | RepeatCount |  | no | no | 0 | 20 | no | 0 |

### #8
- bench: Wooden stonecutter's table
- def: TableStonecutter
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make marble blocks | make marble blocks | no | TargetCount | 350 | no | no | 0 | 20 | yes |
  | make granite blocks | make granite blocks | no | TargetCount | 550 | no | no | 0 | 20 | yes |
  | make limestone blocks | make limestone blocks | no | TargetCount | 370 | no | no | 0 | 20 | no |

### #9
- bench: Fabrication bench
- def: FabricationBench
- powered: yes
- bills:
  | recipe | label | suspended | repeat_mode | target | paused | pause_when_satisfied | skill_min | skill_max | should_do_now |
  |---|---|---|---|---|---|---|---|---|---|
  | make component | make component | no | TargetCount | 25 | no | no | 0 | 20 | yes |
  | make component | make component | no | TargetCount | 25 | no | no | 0 | 20 | yes |
  | make component | make component | no | TargetCount | 25 | no | no | 0 | 20 | yes |

- total_bills: 23
