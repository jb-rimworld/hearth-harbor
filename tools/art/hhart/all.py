"""Imports every texture module so that registry.REG is complete."""
from . import inn, venues, kitchen, casino, bank, ui  # noqa: F401
from . import city, underworld, wellness, icons, symbols, insurance, casino_anim  # noqa: F401
from . import story  # noqa: F401  (1.1.0 content: storyteller, settings/module icons, comms marks)
from . import venues_setup  # noqa: F401  (1.1.0 venues package)
from . import life110  # noqa: F401  (1.1.0 fix2: guest life flecks)
from . import pit  # noqa: F401  (1.2.0 fight pit command icons)
from . import attr_ui  # noqa: F401  (1.4.0 attractions: module icon, page art)
from . import attr_shore, attr_snow, attr_wild, attr_heat, attr_underground, attr_general  # noqa: F401  (1.4.0 attraction themes, one file per content agent)
from . import arcade  # noqa: F401  (1.4.0 arcade)
