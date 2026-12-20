use datalink::NetworkInterface;
use pnet::datalink;

pub(crate) fn print_all_network_mac() {
    let interfaces = datalink::interfaces();

    for interface in interfaces {
        if let Some(mac) = interface.mac {
            println!("Interface: {} MAC Address: {}", interface.name, mac);
        } else {
            println!("Interface: {} has no MAC address.", interface.name);
        }
        println!("  IP addresses: {:?}", interface.ips);

    }
}

pub(crate) fn get_network_interface_by_name(name: &str) -> Option<NetworkInterface> {
    let interfaces = datalink::interfaces();

    interfaces.iter().find(|dev| dev.name == name).cloned()
}


#[test]
fn test_get_dns() {
    print_all_network_mac()
}use windows_sys::Win32::NetworkManagement::IpHelper::*;
use windows_sys::Win32::Networking::WinSock::{SOCKET_ADDRESS, SOCKADDR_IN, AF_INET};
use std::net::Ipv4Addr;

#[derive(Default)]
pub struct Wired {
    pub ip:[u8;4],
    pub mask:[u8;4],
    pub gateway:[u8;4],
    pub dns:Vec<Ipv4Addr>,
    pub dhcp:bool,
}
unsafe fn address(a:SOCKET_ADDRESS)->Option<Ipv4Addr> {
    if a.lpSockaddr.is_null() || a.iSockaddrLength < std::mem::size_of::<SOCKADDR_IN>() as i32 {return None}
    let s=&*a.lpSockaddr.cast::<SOCKADDR_IN>();
    if s.sin_family!=AF_INET{return None}
    Some(Ipv4Addr::from(s.sin_addr.S_un.S_addr.to_ne_bytes()))
}
pub fn parameters(mac:&[u8])->Option<Wired> {
    let mut size=16384u32;
    for _ in 0..3 {
        if size>4*1024*1024{return None}
        // Windows returns linked lists entirely inside this aligned buffer.
        let mut storage=vec![0u64;(size as usize+7)/8];
        let mut p=storage.as_mut_ptr().cast::<IP_ADAPTER_ADDRESSES_LH>();
        unsafe {
            let code=GetAdaptersAddresses(AF_INET as u32,GAA_FLAG_INCLUDE_GATEWAYS|GAA_FLAG_SKIP_ANYCAST|GAA_FLAG_SKIP_MULTICAST,std::ptr::null(),p,&mut size);
            if code==111{continue}
            if code!=0{return None}
            while let Some(a)=p.as_ref(){
                p=a.Next;
                if a.PhysicalAddressLength!=6 || &a.PhysicalAddress[..6]!=mac || a.OperStatus!=1{continue}
                let mut out=Wired{dhcp:a.Anonymous2.Flags & IP_ADAPTER_DHCP_ENABLED!=0,..Default::default()};
                let mut u=a.FirstUnicastAddress;
                while let Some(v)=u.as_ref(){
                    u=v.Next;
                    if let Some(ip)=address(v.Address){
                        let bits=v.OnLinkPrefixLength;
                        if bits>32 || ip.is_link_local() || ip.is_unspecified(){continue}
                        out.ip=ip.octets();
                        out.mask=u32::MAX.checked_shl(32-bits as u32).unwrap_or(0).to_be_bytes();
                        break;
                    }
                }
                if let Some(g)=a.FirstGatewayAddress.as_ref(){
                    if let Some(ip)=address(g.Address){out.gateway=ip.octets();}
                }
                let mut q=a.FirstDnsServerAddress;
                while let Some(v)=q.as_ref(){
                    if let Some(ip)=address(v.Address){out.dns.push(ip)}
                    if out.dns.len()>=3{break}
                    q=v.Next;
                }
                return Some(out)
            }
        }
        break
    }
    None
}
