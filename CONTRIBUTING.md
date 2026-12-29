# Contributing

Keep data collection separate from interpretation. Add tests for missing data, contradictory signals and confirmed faults. Use synthetic fixtures and documentation-only networks. Never automate stress tests or repairs.

Follow INSTALLATION.md for desktop tests. In a clean Python 3.12 virtual environment run

~~~sh
python -m pip install -r central/server/requirements.txt
python -B central/tests/test_public.py
node --check central/web/app.js
~~~

Review the complete diff and generated files for identifying information. Include test evidence, platform limitations and dependency changes. Confirm contribution rights before submitting code.
