# Builds MLData/intent_training.csv for the Ask GastoGuru intent classifier.
# Columns: Question, Intent, Group.  Group = the base phrasing, so every variant of one phrasing
# stays on the same side of the train/test split (the accuracy is measured on phrasings it never saw).
# Add phrasings (English, Tagalog, Bisaya) to the lists and run:  python tools/generate_intent_data.py
import csv, os, random, re
random.seed(11)

def norm(t):
    # Must match IntentModel.Clean in C#
    t = t.lower()
    t = re.sub(r"(?:php|₱)?\s*\d[\d,]*(?:\.\d+)?\s*(?:k\b|thousand|libo)?", " amt ", t)
    t = re.sub(r"[^\w\s]", " ", t)
    return re.sub(r"\s+", " ", t).strip()

PERIODS = ["this week", "this month", "today", "this cutoff", "ngayon", "karon", "karong semana", "karong bulan", "ngayong linggo", "this month so far"]
MONEY = ["500", "1,500", "php 250", "₱300", "5k", "120", "₱2,000", "php 800", "50", "1000", "2k", "75.50"]
ITEMS = ["laptop", "phone", "motorbike", "ipad", "camera", "bike", "shoes", "console", "tablet", "motor"]

I = {
"allowance_left": """how much allowance do I have left|how much money do I have left {period}|what is my remaining budget|how much is left of my allowance|how much can I still spend|remaining balance of my allowance|how much do I have left to spend {period}|is there anything left in my budget|pila pa akong allowance|pila na lang akong kwarta|pila pa akong nabilin nga kwarta|pila pa ang akong sweldo nga nabilin|magkano na lang natitira sa allowance ko|magkano pa ang pera ko|ilan pa ang natitira kong budget|may natitira pa ba akong pera {period}|how much salary is left|how much of my budget is left|what is left of my money|how much do I still have|do I still have money left|show my remaining allowance|remaining budget {period}|how much have I got left to spend|pila pa akong mabilin {period}|unsa pa akong nabilin nga allowance|ano ang natitira kong allowance|balance of my budget""".split("|"),
"can_afford": """can I still afford {amt}|can I afford {amt} {period}|can I still afford a {amt} meetup {period}|is it ok to spend {amt}|do I have enough for {amt}|is {amt} too much for my budget|can I afford a {goal} for {amt}|would {amt} break my budget|can I treat my friends, it costs {amt}|kaya ba nako ang {amt}|kaya pa ba ang {amt} {period}|pwede ba akong gumastos ng {amt}|kaya ko pa ba ang {amt} nga gasto|mahimo ba nako mogasto og {amt}|abot pa ba ang pera ko sa {amt}|is {amt} okay for my budget {period}|if I spend {amt} will I still have enough|can I still go out, it is {amt}|enough ba ang budget ko for {amt}|puede pa ba ko mo-gasto ug {amt}|can my allowance cover {amt}|should I buy something for {amt}|afford {amt}|is spending {amt} safe for my budget|will I run out if I spend {amt}|can I still join the {amt} trip""".split("|"),
"top_spending": """where did most of my money go|what do I spend the most on|top spending category {period}|which category is the biggest|what is my biggest expense {period}|saan napunta ang pera ko|asa napunta akong kwarta|asa ko nag gasto og dako|unsa akong pinaka dako nga gasto|ano ang pinakamalaki kong gastos|show my top expenses|what category costs me the most|breakdown of my spending {period}|spending breakdown by category|where is my money going|what are my biggest expenses|saan ako pinakamaraming gumastos|which category did I overspend on|main spending {period}|top categories {period}|what ate my allowance|anong umubos ng pera ko|unsa ang nakaubos sa akong kwarta|where does my allowance go|pinakadaghan nako nga gasto|largest spending category""".split("|"),
"category_spending": """how much did I spend on {cat}|how much have I spent on {cat} {period}|total {cat} spending {period}|my {cat} expenses {period}|pila akong gasto sa {cat}|pila na akong nagasto sa {cat} {period}|magkano na nagastos ko sa {cat}|ilan na ang gastos ko sa {cat}|how much for {cat} so far|spending on {cat}|show me my {cat} spending|what did I spend on {cat}|am I overspending on {cat}|how is my {cat} budget doing|{cat} spending so far {period}|{cat} expenses|how much went to {cat}|gasto ko sa {cat} {period}|nagasto nako sa {cat}|limit left for {cat}|how much of my {cat} limit is used|unsa akong gasto sa {cat}|total spent on {cat}|{cat} total|how much on {cat}""".split("|"),
"spent_so_far": """how much have I spent {period}|how much did I spend today|how much did I spend this week|total spent so far|what is my total spending {period}|my spending in the last 7 days|how much did I spend in the last 30 days|how much have I spent so far|pila akong nagasto {period}|pila na akong gasto karon|magkano na ang nagastos ko {period}|ilan na nagastos ko ngayon|how much money did I use {period}|show total expenses {period}|total expenses {period}|did I spend a lot today|how much did I waste {period}|spent so far|gasto ko karong adlawa|nagasto nako karong semana|how much of my allowance have I used|how much allowance have I used|my expenses so far|summary of what I spent|sum of my expenses {period}|what is the total of my expenses""".split("|"),
"goal_progress": """when can I buy my {goal}|how long until I can buy a {goal}|how is my {goal} goal going|progress of my {goal}|how much have I saved for my {goal}|kanus-a nako mapalit ang {goal}|kanus-a ko makapalit og {goal}|kailan ko mabibili ang {goal}|gaano pa katagal bago ko mabili ang {goal}|pila pa akong kulang sa {goal}|magkano pa kulang ko sa {goal}|how close am I to my {goal}|my goals progress|show my goals|how are my goals|am I on track for my {goal}|how many months until my {goal}|pila ka bulan pa para sa {goal}|ilang buwan pa para sa {goal}|how much more do I need for the {goal}|how much is left to save for {goal}|when will I finish paying the {goal}|installment or cash, when can I get the {goal}|savings progress|can I buy the {goal} soon|how fast can I get a {goal}|unsa na ang progress sa akong goals""".split("|"),
"upcoming_needs": """what do I need to save for|what expenses are coming up|upcoming expenses|what is coming up this year|any big expenses soon|what are my planned needs|show my yearly needs|when is my next big expense|what should I prepare for|unsa ang umaabot nga gasto|unsa ang kinahanglan nako i-save|ano ang paparating na gastos|anong kailangan kong paghandaan|do I have school expenses coming|when do I need money for school supplies|how much should I set aside for upcoming needs|next expenses I should prepare for|any events I need money for|what is my next need|plan ahead for expenses|future expenses|anong gastusin ko sa susunod na buwan|unsa akong gasto sa sunod bulan|expenses next month|are there big expenses coming up|what do I need to set aside for|reminder of yearly needs""".split("|"),
"daily_limit": """how much can I spend per day|daily spending limit|how much per day can I spend|what is my daily budget|how much can I spend each day|pila akong pwede gastuhon matag adlaw|pila ang daily budget nako|magkano ang pwede kong gastusin kada araw|ilan ang budget ko bawat araw|daily limit until my next allowance|how much should I spend a day to last until payday|what is my allowed spending today|how much can I spend today|max spend per day|how much a day to stay on budget|pila akong limit karong adlawa|pila akong pwede gastuhon karon|magkano pwede ko gastusin ngayon|budget per day|average I can spend daily|how many pesos a day can I spend|how much to spend a day so it lasts|day by day budget|what is my limit for today|how much is safe to spend today|kada araw na limit""".split("|"),
"help": """what can you do|help|how do I use this|what can I ask you|hi|hello|hey|kumusta|kumusta ka|unsa imong mahimo|ano ang kaya mong gawin|what questions can you answer|who are you|what is GastoGuru|good morning|good evening|musta|hello gastoguru|how does this work|what do you know|show me what you can do|can you help me|tabang|tulong|commands|examples of questions""".split("|"),
"unknown": """what is {amt} {op} {amt}|{amt} {op} {amt}|calculate {amt} {op} {amt}|{amt}|{amt} {amt} {amt}|how much is {amt} dollars in yen|what is the square root of {amt}|is {amt} a prime number|my number is {amt}|how many days until christmas {amt}|what is the capital of france|tell me a joke|write a poem about love|who won the basketball game|what is the weather today|how do I cook adobo|solve this math problem|translate this to spanish|who is the president|recommend a movie|what is the meaning of life|asdf|qwerty|blah blah|are you a robot|do you love me|what is 2 plus 2|how to code in python|tell me about the moon|sing a song|how do I lose weight|can you do my homework|give me a recipe|ano ang lagay ng panahon|unsa ang panahon karon|magkwento ka|what is the best phone|stock market tips|how do I invest in crypto|tell me a story""".split("|"),
}
PRE = ["", "", "", "hi ", "hello ", "pls ", "please ", "hey gastoguru ", "uy ", "quick question "]
SUF = ["", "", "", " po", " please", " ha", " pls", " kaya", " na", " lang"]

def fill(base):
    out = base
    out = out.replace("{op}", random.choice(["+", "-", "*", "/", "x", "plus", "minus", "times", "divided by"]))
    out = out.replace("{amt}", random.choice(MONEY))
    out = out.replace("{cat}", "cat")
    out = out.replace("{goal}", "goal" if random.random() < 0.55 else random.choice(ITEMS))
    out = out.replace("{period}", random.choice(PERIODS))
    return out

rows = set()
for intent, bases in I.items():
    for i, base in enumerate(bases):
        group = f"{intent}-{i}"
        for _ in range(7):
            text = norm(random.choice(PRE) + fill(base) + random.choice(SUF))
            rows.add((text, intent, group))
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, "..", "MLData", "intent_training.csv")
with open(out, "w", newline="", encoding="utf-8") as f:
    w = csv.writer(f, quoting=csv.QUOTE_ALL)
    w.writerow(["Question", "Intent", "Group"])
    for r in sorted(rows):
        w.writerow(r)
print(len(rows), "rows,", sum(len(b) for b in I.values()), "base phrasings ->", out)
