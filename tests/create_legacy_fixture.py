import sqlite3, hashlib, struct, base64, secrets, datetime, pathlib, sys
path=pathlib.Path(sys.argv[1])
if path.exists(): raise SystemExit('Use a fresh test database path')
def password(value):
    salt=secrets.token_bytes(16)
    key=hashlib.pbkdf2_hmac('sha512',value.encode(),salt,100000,32)
    return base64.b64encode(b'\x01'+struct.pack('>III',2,100000,16)+salt+key).decode()
c=sqlite3.connect(path)
c.executescript('''CREATE TABLE Users(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, Email TEXT NOT NULL, PasswordHash TEXT NOT NULL, IsOwner INTEGER NOT NULL);
CREATE UNIQUE INDEX IX_Users_Email ON Users(Email);
CREATE TABLE Bookings(Id INTEGER PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, ServiceId INTEGER NOT NULL, StylistId INTEGER NOT NULL, Date TEXT NOT NULL, StartMinute INTEGER NOT NULL, Duration INTEGER NOT NULL, Price TEXT NOT NULL, Status TEXT NOT NULL, Notes TEXT NOT NULL, Style TEXT NOT NULL, FOREIGN KEY(UserId) REFERENCES Users(Id));''')
c.execute('INSERT INTO Users(Name,Email,PasswordHash,IsOwner) VALUES(?,?,?,?)',('Legacy owner','owner@example.test',password('OwnerTesting123!'),1))
c.execute('INSERT INTO Users(Name,Email,PasswordHash,IsOwner) VALUES(?,?,?,?)',('Legacy customer','legacy@example.test',password('CustomerTesting123!'),0))
yesterday=(datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).date()-datetime.timedelta(days=1)).isoformat()
c.execute('INSERT INTO Bookings(UserId,ServiceId,StylistId,Date,StartMinute,Duration,Price,Status,Notes,Style) VALUES(?,?,?,?,?,?,?,?,?,?)',(2,1,1,yesterday,600,60,'250','Completed','Legacy appointment retained','Soft layered bob'))
c.commit();c.close();print('Created a disposable version-1 database fixture.')
