FROM python:3.13-alpine
WORKDIR /app
COPY list.py accounts.py ./
ENV DATA_DIR=/data
EXPOSE 8080
CMD ["python", "-u", "list.py"]
