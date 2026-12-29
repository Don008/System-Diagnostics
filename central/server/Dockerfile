FROM python:3.12-slim
WORKDIR /app
ENV PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1
COPY requirements.txt .
RUN pip install --no-cache-dir --disable-pip-version-check -r requirements.txt
COPY *.py schema.sql ./
USER 10001:10001
CMD ["python","-m","uvicorn","main:app","--host","0.0.0.0","--port","8000","--limit-concurrency","32","--no-access-log"]
