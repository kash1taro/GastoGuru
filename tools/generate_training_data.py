# Builds MLData/expense_training.csv, the labelled data the ML.NET model is trained on.
# Columns: Note, Category, Item (the base item, used to keep all variants of one item
# on the same side of the train/test split).
# Add more items to the lists and run again:  python tools/generate_training_data.py
import csv, random, os
random.seed(7)
ITEMS = {
 "Food": "jollibee,mcdo,chowking,mang inasal,greenwich,kfc,lunch,dinner,breakfast,snacks,meryenda,merienda,siomai,puso,lechon manok,ngohiong,larsian,lugaw,pancit,kan-on,rice,ulam,sud-an,bugas,carinderia,turo-turo,milk tea,coffee,kape,starbucks,bread,pan de sal,tinapay,softdrinks,coke,mineral water,fishball,kwek-kwek,bbq,isaw,burger,fries,pizza,shawarma,halo-halo,ice cream,groceries,grocery,itlog,eggs,noodles,pancit canton,sardinas,de lata,saging,fruits,siopao,tempura,kakanin,puto,budbud,chicharon,ministop food,foodpanda,grabfood,canteen,baon,sinugba,lechon,tuslob buwa,sutukil".split(","),
 "Transport": "jeep,jeepney,pamasahe,plete,fare,tricycle,trike,habal-habal,habal,angkas,joyride,move it,grab car,taxi,bus,ceres bus,mybus,beep card,modern jeep,gas,gasolina,parking,ferry,pumpboat,padyak,toll fee,motor gas,taxi fare,bus fare,jeep fare".split(","),
 "School Supplies": "notebook,ballpen,pen,pencil,bond paper,yellow pad,intermediate pad,printing,print,xerox,photocopy,folder,envelope,long folder,calculator,scientific calculator,textbook,book,module,art materials,crayons,illustration board,manila paper,cartolina,highlighter,ruler,stapler,binding,lab gown,school id,flash drive,project materials,thesis printing,index card,uniform,school bag,ink refill,printer ink".split(","),
 "Load/Internet": "load,regular load,globe load,smart load,tm load,tnt load,dito load,gomo,gosurf,giga,unli data,data promo,wifi,pldt,converge,internet,pocket wifi,prepaid wifi,gcash load,promo,e-load,data,sim card".split(","),
 "Entertainment": "movie,cinema,sine,netflix,spotify,youtube premium,disney plus,mobile legends diamonds,ml diamonds,codm cp,valorant points,steam game,games,concert,videoke,karaoke,bowling,arcade,timezone,outing,beach outing,swimming,resort,gala,inuman,billiards,comshop,kpop album,bar,mall gala".split(","),
 "Bills": "rent,boarding house,boarding,dorm,bedspace,electric bill,kuryente,veco,water bill,mcwd,tuition,enrollment fee,misc fee,laundry,laba,insurance,philhealth,sss,pag-ibig,loan payment,credit card,installment,monthly amortization,association dues".split(","),
 "Personal Needs": "shampoo,sabon,soap,toothpaste,toothbrush,lotion,deodorant,napkin,sanitary pad,tissue,alcohol,vitamins,medicine,tambal,biogesic,haircut,gupit,salon,clothes,shirt,sapatos,shoes,slippers,tsinelas,underwear,facial wash,sunscreen,skincare,face mask,contact lens,eyeglasses,toiletries,conditioner".split(","),
 "Others": "gift,regalo,donation,offering,church,abuloy,padala,ambag,contribution,birthday gift,pasalubong,penalty,fine,misc,random,lost money,pet food,vet,repair,cellphone repair".split(","),
}
PRE = ["", "", "bought ", "buy ", "paid ", "pay ", "pang-"]
SUF = ["", "", " today", " sa school", " ganina", " kagahapon", " with friends", " for the week", " (shared)", " ni mama"]
rows = set()
for cat, items in ITEMS.items():
    for item in items:
        item = item.strip()
        rows.add((item, cat, item))
        for _ in range(5):
            rows.add(((random.choice(PRE) + item + random.choice(SUF)).strip(), cat, item))
here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(here, "..", "MLData", "expense_training.csv")
with open(out, "w", newline="", encoding="utf-8") as f:
    w = csv.writer(f, quoting=csv.QUOTE_ALL)
    w.writerow(["Note", "Category", "Item"])
    for r in sorted(rows):
        w.writerow(r)
print(len(rows), "rows written to", out)