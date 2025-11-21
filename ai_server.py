from fastapi import FastAPI, Request
from groq import Groq
import uvicorn
import os

app = FastAPI()
client = Groq(api_key=os.getenv("GROQ_API_KEY"))

@app.post("/assist")
async def assist(request: Request):
    data = await request.json()
    command = data.get("command", "")
    context = data.get("context", {})

    # You can feed context into the model if needed
    messages = [
        {"role": "system", "content": "You are an AI assistant in a VR sandbox game. Respond briefly and clearly."},
        {"role": "user", "content": f"Command: {command}\nContext: {context}"}
    ]

    completion = client.chat.completions.create(
        model="meta-llama/llama-4-scout-17b-16e-instruct",
        messages=messages,
        temperature=0.8,
        max_completion_tokens=256,
    )

    reply = completion.choices[0].message["content"]
    return {"response": reply}

if __name__ == "__main__":
    uvicorn.run(app, host="127.0.0.1", port=5000)
